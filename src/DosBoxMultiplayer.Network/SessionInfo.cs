using System;
using System.Net;

namespace DosBoxMultiplayer.Network
{
    public sealed class SessionInfo
    {
        public Guid SessionId { get; set; }
        public string GameId { get; set; }
        public string GameVersion { get; set; }
        public string HostName { get; set; }
        public string RoomName { get; set; }
        public string Protocol { get; set; }
        public int Port { get; set; }
        public IPAddress Address { get; set; }

        internal SessionInfo Copy()
        {
            return new SessionInfo { SessionId = SessionId, GameId = GameId, GameVersion = GameVersion,
                HostName = HostName, RoomName = RoomName, Protocol = Protocol, Port = Port, Address = Address };
        }
    }
}
