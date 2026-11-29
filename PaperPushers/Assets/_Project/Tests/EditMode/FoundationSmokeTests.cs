using NUnit.Framework;
using PaperPushers.Networking;
using UnityEngine;

namespace PaperPushers.Tests
{
    /// <summary>
    /// P0.3 smoke tests: prove the assembly split works and the test runner is wired up.
    /// </summary>
    public class FoundationSmokeTests
    {
        [TestCase("PaperPushers.Networking.ConnectionManager")]
        [TestCase("PaperPushers.Networking.SteamLobby")]
        [TestCase("PaperPushers.Networking.DevMenu")]
        [TestCase("PaperPushers.Platform.SteamBootstrap")]
        [TestCase("PaperPushers.Player.PlayerController")]
        [TestCase("PaperPushers.Player.PlayerIdentity")]
        [TestCase("PaperPushers.Player.PlayerInputReader")]
        public void RuntimeTypesLiveInRuntimeAssembly(string typeName)
        {
            System.Type type = typeof(ConnectionManager).Assembly.GetType(typeName);
            Assert.That(type, Is.Not.Null, $"{typeName} should compile into PaperPushers.Runtime");
        }

        [Test]
        public void UnwiredConnectionManagerRefusesToStart()
        {
            var go = new GameObject("ConnectionManager (test)");
            try
            {
                // Edit mode: Awake/OnEnable don't run, so every serialized reference is null.
                ConnectionManager cm = go.AddComponent<ConnectionManager>();

                Assert.That(cm.IsBusy, Is.False);
                Assert.That(cm.HostLocal(), Is.False);
                Assert.That(cm.JoinLocal("localhost"), Is.False);
                Assert.That(cm.Mode, Is.EqualTo(ConnectionManager.ConnectionMode.None));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
