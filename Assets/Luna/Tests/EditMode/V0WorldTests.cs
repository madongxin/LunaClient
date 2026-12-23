using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading;
using Luna.Map;
using Luna.Network;
using Luna.Protocol;
using NUnit.Framework;

namespace Luna.Tests.EditMode
{
    public sealed class V0WorldTests
    {
        static HelloMapCatalog Catalog(out PortalDef gate)
        {
            var line = new MapManifestEntry { MapTemplateId = 1002, Kind = "LINE" };
            var trial = new MapManifestEntry { MapTemplateId = 2199, Kind = "DUNGEON", VisualMapTemplateId = 1001 };
            gate = new PortalDef { FromMapTemplateId = 1002, ToMapTemplateId = 2199,
                PortalId = "outpost_trial", Position = new Vec3 { X = 316, Z = 204 }, TriggerRadius = 4 };
            line.Portals.Add(gate);
            var maps = new HelloMapCatalog();
            maps.Replace(new[] { line, trial });
            return maps;
        }

        [Test]
        public void DungeonPromptUsesHorizontalServerRadius()
        {
            var maps = Catalog(out var gate);
            Assert.AreSame(gate, maps.NearbyDungeon(1002, 320, 204));
            Assert.IsNull(maps.NearbyDungeon(1002, 320.1f, 204));
            Assert.IsNull(maps.NearbyDungeon(2199, 316, 204));
        }

        [Test]
        public void InvalidOrMisdirectedPortalIsNotOffered()
        {
            var maps = Catalog(out var gate);
            gate.FromMapTemplateId = 1001;
            Assert.IsNull(maps.NearbyDungeon(1002, 316, 204));
            gate.FromMapTemplateId = 1002;
            gate.ToMapTemplateId = 1002;
            Assert.IsNull(maps.NearbyDungeon(1002, 316, 204));
            gate.ToMapTemplateId = 2199;
            gate.TriggerRadius = 0;
            Assert.IsNull(maps.NearbyDungeon(1002, 316, 204));
        }

        [Test]
        public void VaultVisualDoesNotChangeDungeonIdentity()
        {
            var maps = Catalog(out _);
            Assert.IsTrue(maps.IsVault(2199));
            Assert.IsTrue(maps.IsVault(2102));
            Assert.IsFalse(maps.IsVault(1002));
            Assert.AreEqual(2199UL, maps.Find(2199).MapTemplateId);
            maps.Replace(null);
            Assert.IsNull(maps.NearbyDungeon(1002, 316, 204));
            Assert.IsFalse(maps.IsVault(2199));
        }

        [Test]
        public void ExportedGridBytesMatchHelloAndSidecar()
        {
            string grid = Path.Combine(UnityEngine.Application.dataPath, "..", "maps", "1002.grid.json");
            using (var sha = SHA256.Create())
            {
                string digest = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(grid)))
                    .Replace("-", "").ToLowerInvariant();
                Assert.AreEqual(HelloMapCatalog.LineHash, digest);
                Assert.AreEqual(digest, File.ReadAllText(grid + ".sha256").Trim());
            }
        }

        [Test]
        public void ClosedHandshakeRejectsRequestsBeforeMainThreadPumpsDisconnect()
        {
            var dispatcher = new QueueDispatcher();
            var conn = new GameConnection(dispatcher);
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                var connect = conn.ConnectAsync("127.0.0.1", ((IPEndPoint)server.LocalEndpoint).Port, CancellationToken.None);
                using (server.AcceptTcpClient()) connect.GetAwaiter().GetResult();
                Assert.IsTrue(SpinWait.SpinUntil(() => !conn.TransportOpen && dispatcher.Backlog >= 3, 4000));
                Assert.Throws<LunaException>(() => conn.RequestAsync(
                    new GameRequest { MapPing = new MapPingReq() }, TimeSpan.FromSeconds(3), CancellationToken.None));
                Assert.AreEqual(0, conn.SendQueueDepth);
                dispatcher.Pump();
                Assert.AreEqual(ConnectionState.Disconnected, conn.State);
            }
            finally
            {
                server.Stop();
                if (conn.State != ConnectionState.Disconnected)
                    conn.DisconnectAsync(DisconnectReason.ClientRequest, CancellationToken.None).GetAwaiter().GetResult();
            }
        }
    }
}

