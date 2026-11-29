using System.Collections;
using NUnit.Framework;
using PaperPushers.Networking;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Automated part of SETUP.md Checkpoint 1: load the generated dev scene, host a local
    /// (Tugboat) game and check exactly one player spawns and is owned by the host's client.
    /// Walking around still needs a human.
    /// </summary>
    public class HostSmokeTests
    {
        private const string SceneName = "Office_PaperclipCo";
        private const float TimeoutSeconds = 10f;

        [UnitySetUp]
        public IEnumerator LoadDevScene()
        {
            // Steam may not be running on the test machine; SteamBootstrap only warns then.
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return null;
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator StopNetworking()
        {
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.Disconnect();
            yield return null;
        }

        [UnityTest]
        public IEnumerator HostLocalSpawnsOneOwnedPlayer()
        {
            ConnectionManager cm = ConnectionManager.Instance;
            Assert.That(cm, Is.Not.Null, "Dev scene should contain a ConnectionManager — rebuild it");

            Assert.That(cm.HostLocal(), Is.True, "HostLocal should start");

            PlayerController[] players = new PlayerController[0];
            float deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (Time.realtimeSinceStartup < deadline)
            {
                players = Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
                // The server spawns the player a tick before the host's client processes the spawn
                // and gains ownership, so wait for ownership rather than just existence.
                if (cm.IsClientConnected && players.Length > 0 && players[0].IsOwner)
                    break;
                yield return null;
            }

            Assert.That(cm.IsServerRunning, Is.True, "server should be running");
            Assert.That(cm.IsClientConnected, Is.True, "host client should connect within the timeout");
            Assert.That(cm.Mode, Is.EqualTo(ConnectionManager.ConnectionMode.Local));
            Assert.That(players.Length, Is.EqualTo(1), "exactly one player should spawn for the host");
            Assert.That(players[0].IsOwner, Is.True, "the host's client should own its player");

            cm.Disconnect();
            deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            while (cm.IsBusy && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(cm.IsBusy, Is.False, "Disconnect should stop client and server");
        }
    }
}
