using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace DosBoxMultiplayer.Network
{
    public sealed class DiscoveryErrorEventArgs : EventArgs
    {
        public Exception Exception { get; private set; }
        internal DiscoveryErrorEventArgs(Exception exception) { Exception = exception; }
    }

    public sealed class DiscoveryService : IDisposable
    {
        private sealed class Adapter
        {
            internal IPAddress Address;
            internal IPAddress Broadcast;
        }
        private sealed class Entry
        {
            internal SessionInfo Session;
            internal long LastSeen;
        }
        private readonly object gate = new object();
        private readonly object eventGate = new object();
        private readonly int port;
        private readonly IPAddress selectedAddress;
        private readonly Dictionary<string, Entry> sessions = new Dictionary<string, Entry>();
        private List<Adapter> adapters = new List<Adapter>();
        private Socket receiver;
        private Thread thread;
        private Timer timer;
        private SessionInfo advertising;
        private long lastAdvertisement;
        private int generation;
        private bool disposed;

        public event EventHandler SessionsChanged;
        public event EventHandler<DiscoveryErrorEventArgs> Error;

        public static bool IsValidLabel(string value, bool required)
        {
            return DiscoveryProtocol.Label(value, required);
        }

        public DiscoveryService(int discoveryPort, string adapterAddress)
        {
            if (discoveryPort < 1 || discoveryPort > 65535) throw new ArgumentOutOfRangeException("discoveryPort");
            port = discoveryPort;
            if (!String.IsNullOrEmpty(adapterAddress))
            {
                IPAddress address;
                if (!IPAddress.TryParse(adapterAddress, out address) || !DiscoveryProtocol.UsableAddress(address))
                    throw new ArgumentException("The adapter address must be a usable non-loopback IPv4 address.", "adapterAddress");
                selectedAddress = address;
            }
        }

        private void CheckDisposed()
        {
            if (disposed) throw new ObjectDisposedException("DiscoveryService");
        }

        private List<Adapter> FindAdapters()
        {
            List<Adapter> result = new List<Adapter>();
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation item in nic.GetIPProperties().UnicastAddresses)
                {
                    IPAddress address = item.Address;
                    if (!DiscoveryProtocol.UsableAddress(address) || (selectedAddress != null && !selectedAddress.Equals(address))) continue;
                    IPAddress mask = item.IPv4Mask;
                    if (mask == null || mask.AddressFamily != AddressFamily.InterNetwork) continue;
                    byte[] ip = address.GetAddressBytes();
                    byte[] bits = mask.GetAddressBytes();
                    byte[] broadcast = new byte[4];
                    for (int i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~bits[i]);
                    if (new IPAddress(broadcast).Equals(address)) continue;
                    result.Add(new Adapter { Address = address, Broadcast = new IPAddress(broadcast) });
                }
            }
            if (result.Count == 0) throw new InvalidOperationException("No active IPv4 broadcast adapter matches the selection.");
            return result;
        }

        public void Start()
        {
            lock (gate)
            {
                CheckDisposed();
                if (receiver != null) return;
                List<Adapter> found = FindAdapters();
                Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                try
                {
                    socket.ExclusiveAddressUse = true;
                    socket.Bind(new IPEndPoint(IPAddress.Any, port));
                }
                catch { socket.Close(); throw; }
                adapters = found;
                receiver = socket;
                int current = ++generation;
                thread = new Thread(delegate() { Receive(socket, current); });
                thread.IsBackground = true;
                try
                {
                    thread.Start();
                    timer = new Timer(Tick, current, 1000, 1000);
                }
                catch
                {
                    receiver = null;
                    generation++;
                    socket.Close();
                    throw;
                }
            }
        }

        private static string Key(SessionInfo session)
        {
            return session.SessionId.ToString("D") + "/" + session.Address.ToString();
        }

        private static bool Same(SessionInfo a, SessionInfo b)
        {
            return a.GameId == b.GameId && a.GameVersion == b.GameVersion && a.HostName == b.HostName &&
                a.RoomName == b.RoomName && a.Protocol == b.Protocol && a.Port == b.Port;
        }

        private void Receive(Socket socket, int current)
        {
            byte[] buffer = new byte[DiscoveryProtocol.MaximumBytes + 1];
            while (true)
            {
                try
                {
                    EndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    int count = socket.ReceiveFrom(buffer, ref remote);
                    SessionInfo session;
                    bool goodbye;
                    if (!DiscoveryProtocol.TryParse(buffer, count, ((IPEndPoint)remote).Address, port, out session, out goodbye)) continue;
                    bool changed = false;
                    lock (gate)
                    {
                        if (disposed || generation != current || receiver != socket) return;
                        if (advertising != null && advertising.SessionId == session.SessionId) continue;
                        string key = Key(session);
                        Entry existing;
                        if (goodbye) changed = sessions.Remove(key);
                        else if (sessions.TryGetValue(key, out existing))
                        {
                            changed = !Same(existing.Session, session);
                            existing.Session = session;
                            existing.LastSeen = Stopwatch.GetTimestamp();
                        }
                        else if (sessions.Count < 128)
                        {
                            sessions.Add(key, new Entry { Session = session, LastSeen = Stopwatch.GetTimestamp() });
                            changed = true;
                        }
                    }
                    if (changed) NotifyChanged();
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.MessageSize) continue;
                    lock (gate) { if (disposed || generation != current || receiver != socket) return; }
                    NotifyError(ex);
                    return;
                }
                catch (Exception ex)
                {
                    lock (gate) { if (disposed || generation != current || receiver != socket) return; }
                    NotifyError(ex);
                }
            }
        }

        private bool Expire()
        {
            long now = Stopwatch.GetTimestamp();
            List<string> expired = new List<string>();
            foreach (KeyValuePair<string, Entry> pair in sessions)
                if ((now - pair.Value.LastSeen) / (double)Stopwatch.Frequency >= 7.0) expired.Add(pair.Key);
            foreach (string key in expired) sessions.Remove(key);
            return expired.Count != 0;
        }

        private void Send(byte[] packet)
        {
            Exception first = null;
            foreach (Adapter adapter in adapters)
            {
                try
                {
                    using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                    {
                        socket.EnableBroadcast = true;
                        socket.Bind(new IPEndPoint(adapter.Address, 0));
                        socket.SendTo(packet, new IPEndPoint(adapter.Broadcast, port));
                    }
                }
                catch (SocketException ex) { if (first == null) first = ex; }
            }
            if (first != null) throw new InvalidOperationException("Failed to send discovery on at least one adapter.", first);
        }

        private void Tick(object state)
        {
            bool changed = false;
            Exception error = null;
            lock (gate)
            {
                if (disposed || receiver == null || generation != (int)state) return;
                changed = Expire();
                long now = Stopwatch.GetTimestamp();
                if (advertising != null && (now - lastAdvertisement) / (double)Stopwatch.Frequency >= 2.0)
                {
                    lastAdvertisement = now;
                    try { Send(DiscoveryProtocol.Serialize(advertising, false)); }
                    catch (Exception ex) { error = ex; }
                }
            }
            if (changed) NotifyChanged();
            if (error != null) NotifyError(error);
        }

        public void Refresh()
        {
            bool changed;
            lock (gate)
            {
                CheckDisposed();
                if (receiver == null) throw new InvalidOperationException("Start the discovery service first.");
                adapters = FindAdapters();
                changed = Expire();
            }
            if (changed) NotifyChanged();
        }

        public List<SessionInfo> GetSessions()
        {
            lock (gate)
            {
                CheckDisposed();
                List<SessionInfo> result = new List<SessionInfo>();
                foreach (Entry entry in sessions.Values) result.Add(entry.Session.Copy());
                return result;
            }
        }

        public void StartAdvertising(SessionInfo session)
        {
            if (session == null) throw new ArgumentNullException("session");
            SessionInfo copy = session.Copy();
            if (!DiscoveryProtocol.Valid(copy, port)) throw new ArgumentException("Invalid session metadata or game port.", "session");
            byte[] packet = DiscoveryProtocol.Serialize(copy, false);
            bool changed = false;
            Exception goodbyeError = null;
            lock (gate)
            {
                CheckDisposed();
                if (receiver == null) throw new InvalidOperationException("Start the discovery service first.");
                if (advertising != null && advertising.SessionId != copy.SessionId)
                {
                    try { Send(DiscoveryProtocol.Serialize(advertising, true)); }
                    catch (Exception ex) { goodbyeError = ex; }
                    advertising = null;
                }
                Send(packet);
                advertising = copy;
                lastAdvertisement = Stopwatch.GetTimestamp();
                List<string> self = new List<string>();
                foreach (KeyValuePair<string, Entry> item in sessions)
                    if (item.Value.Session.SessionId == copy.SessionId) self.Add(item.Key);
                foreach (string key in self) sessions.Remove(key);
                changed = self.Count != 0;
            }
            if (goodbyeError != null) NotifyError(goodbyeError);
            if (changed) NotifyChanged();
        }

        public void StopAdvertising()
        {
            Exception error = null;
            lock (gate)
            {
                CheckDisposed();
                if (advertising == null) return;
                try { Send(DiscoveryProtocol.Serialize(advertising, true)); }
                catch (Exception ex) { error = ex; }
                advertising = null;
            }
            if (error != null) NotifyError(error);
        }

        public void Stop() { StopCore(false); }

        private void StopCore(bool disposing)
        {
            Thread oldThread;
            Timer oldTimer;
            Exception error = null;
            bool changed;
            lock (gate)
            {
                if (!disposing) CheckDisposed();
                if (disposing && disposed) return;
                if (disposing) disposed = true;
                if (advertising != null)
                {
                    try { Send(DiscoveryProtocol.Serialize(advertising, true)); }
                    catch (Exception ex) { error = ex; }
                    advertising = null;
                }
                ++generation;
                oldTimer = timer; timer = null;
                oldThread = thread; thread = null;
                if (receiver != null) receiver.Close();
                receiver = null;
                changed = sessions.Count != 0;
                sessions.Clear();
            }
            if (oldTimer != null) oldTimer.Dispose();
            if (oldThread != null && oldThread != Thread.CurrentThread) oldThread.Join(2000);
            if (error != null && !disposing) NotifyError(error);
            if (changed && !disposing) NotifyChanged();
        }

        private void NotifyChanged()
        {
            lock (eventGate)
            {
                EventHandler handler;
                lock (gate) { if (disposed) return; handler = SessionsChanged; }
                if (handler != null) { try { handler(this, EventArgs.Empty); } catch { } }
            }
        }

        private void NotifyError(Exception error)
        {
            lock (eventGate)
            {
                EventHandler<DiscoveryErrorEventArgs> handler;
                lock (gate) { if (disposed) return; handler = Error; }
                if (handler != null) { try { handler(this, new DiscoveryErrorEventArgs(error)); } catch { } }
            }
        }

        public void Dispose()
        {
            StopCore(true);
            lock (eventGate) { }
        }
    }
}
