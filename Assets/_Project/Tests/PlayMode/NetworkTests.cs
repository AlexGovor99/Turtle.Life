using System.Collections;
using System.Net;
using System.Net.Sockets;
using NUnit.Framework;
using TurtleLife.Networking;
using TurtleLife.Characters;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TurtleLife.Tests
{
    public sealed class NetworkInputTests : InputTestFixture
    {
        [UnityTest]
        public IEnumerator GamepadCanResumeAfterOpeningSessionMenu()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var pad = InputSystem.AddDevice<Gamepad>();
            var host = Object.FindAnyObjectByType<NetworkDemo>();
            var camera = Camera.main.GetComponent<TurtleCamera>();
            host.StartHost(IPAddress.Loopback, 0);
            using (var guest = new TurtleLink(new TcpClient("127.0.0.1", host.ListeningPort)))
            {
                guest.Output[0] = TurtleLink.CommandFrame;
                float deadline = Time.realtimeSinceStartup + 3;
                while (!host.Connected && Time.realtimeSinceStartup < deadline)
                {
                    guest.Send();
                    yield return null;
                }
                Assert.IsTrue(host.Connected);
                Cursor.lockState = CursorLockMode.None;
                yield return null;
                Assert.IsFalse(camera.enabled);
                InputSystem.QueueStateEvent(pad, new GamepadState { buttons = 1u << (int)GamepadButton.South });
                yield return null;
                Assert.IsTrue(camera.enabled);
            }
            yield return null;
        }
    }

    public sealed class NetworkTests
    {
        [UnityTest]
        public IEnumerator RespawnAvoidsOccupiedSlotForBothPlayers()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var host = Object.FindAnyObjectByType<NetworkDemo>();
            host.StartHost(IPAddress.Loopback, 0);
            using (var guest = new TurtleLink(new TcpClient("127.0.0.1", host.ListeningPort)))
            {
                guest.Output[0] = TurtleLink.CommandFrame;
                float deadline = Time.realtimeSinceStartup + 3;
                while (!host.Connected && Time.realtimeSinceStartup < deadline)
                {
                    guest.Send();
                    yield return null;
                }
                Assert.IsTrue(host.Connected);
                var green = GameObject.Find("Turtle").GetComponent<TurtleMotor>();
                var orange = GameObject.Find("Peer").GetComponent<TurtleMotor>();
                Vector3 left = green.transform.position, right = orange.transform.position;
                orange.Teleport(left);
                green.Teleport(Vector3.down * 10);
                yield return null;
                Assert.AreEqual(right.x, green.transform.position.x, .05f);
                orange.Teleport(new Vector3(0, .1f, -6));
                guest.Output[6] = 1;
                deadline = Time.realtimeSinceStartup + 3;
                while (orange.transform.position.z < -5.5f && Time.realtimeSinceStartup < deadline)
                {
                    guest.Send();
                    yield return null;
                }
                Assert.AreEqual(left.x, orange.transform.position.x, .05f);
                Assert.AreEqual(right.x, green.transform.position.x, .05f);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator BothPlayersMustPushToClearTheRamp()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var rock = Object.FindAnyObjectByType<NetworkDemo>().Rock;
            var first = GameObject.Find("Turtle").GetComponent<TurtleMotor>();
            var second = Object.Instantiate(first);
            first.Teleport(new Vector3(-1, .1f, -5));
            second.Teleport(new Vector3(1, .1f, -5));
            var forward = new TurtleCommand { Move = Vector2.up };
            Physics.SyncTransforms();
            for (int i = 0; i < 100; i++)
            {
                first.Tick(forward, Vector3.forward, 1f/60);
                second.Tick(forward, Vector3.forward, 1f/60);
            }
            Vector3 a = first.transform.position, b = second.transform.position;
            Assert.Less(a.z, -3);
            Assert.Less(b.z, -3);
            rock.Step(a, true, b + Vector3.back * 4, true, 3);
            Assert.AreEqual(CooperativeRock.Green, rock.Helpers);
            Assert.AreEqual(0, rock.Progress);
            rock.Step(a, true, b, true, 1);
            Assert.AreEqual(.5f, rock.Progress);
            rock.Step(a, false, b, true, 3);
            Assert.AreEqual(.5f, rock.Progress);
            rock.Step(a, true, b, true, 1);
            Assert.IsTrue(rock.Released);
            rock.Step(a, false, b, false, 2);
            Assert.IsTrue(rock.Finished);
            Physics.SyncTransforms();
            for (int i = 0; i < 125; i++)
            {
                first.Tick(forward, Vector3.forward, 1f/60);
                second.Tick(forward, Vector3.forward, 1f/60);
            }
            Assert.AreEqual(TurtleMovementMode.Water, first.Mode);
            Assert.AreEqual(TurtleMovementMode.Water, second.Mode);
        }

        [UnityTest]
        public IEnumerator IncompatibleFrameClosesSessionAndAllowsRestart()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var host = Object.FindAnyObjectByType<NetworkDemo>();
            host.StartHost(IPAddress.Loopback, 0);
            using (var guest = new TurtleLink(new TcpClient("127.0.0.1", host.ListeningPort)))
            {
                guest.Output[0] = 999;
                Assert.IsTrue(guest.Send());
                float deadline = Time.realtimeSinceStartup + 3;
                while (host.ListeningPort != 0 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.AreEqual(0, host.ListeningPort);
                Assert.IsFalse(host.Connected);
            }
            host.StartHost(IPAddress.Loopback, 0);
            Assert.Greater(host.ListeningPort, 0);
            using (var guest = new TurtleLink(new TcpClient("127.0.0.1", host.ListeningPort)))
            {
                guest.Output[0] = TurtleLink.CommandFrame;
                float deadline = Time.realtimeSinceStartup + 3;
                while (!host.Connected && Time.realtimeSinceStartup < deadline)
                {
                    guest.Send();
                    yield return null;
                }
                Assert.IsTrue(host.Connected);
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HostMovesOnlyGuestAndReleasesPeerOnDisconnect()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var host = Object.FindAnyObjectByType<NetworkDemo>();
            host.StartHost(IPAddress.Loopback, 0);
            using (var guest = new TurtleLink(new TcpClient("127.0.0.1", host.ListeningPort)))
            {
                guest.Output[0] = TurtleLink.CommandFrame;
                guest.Output[2] = 1;
                guest.Output[5] = 1;
                guest.Output[TurtleLink.Interact] = 1;
                float deadline = Time.realtimeSinceStartup + 5;
                bool moved = false;
                while (Time.realtimeSinceStartup < deadline && !moved)
                {
                    guest.Send();
                    yield return null;
                    while (guest.Receive())
                    {
                        Assert.AreEqual((float)TurtleLink.StateFrame, guest.Input[0]);
                        Assert.AreEqual(-5f, guest.Input[3], .05f);
                        Assert.AreEqual(0, guest.Input[TurtleLink.RockProgress]);
                        moved |= guest.Input[8] > -4.5f && guest.Input[TurtleLink.RockHelpers] == CooperativeRock.Orange;
                    }
                }
                Assert.IsTrue(host.Connected);
                Assert.IsTrue(moved);
            }
            for (int i = 0; i < 60 && host.Connected; i++) yield return null;
            Assert.IsFalse(host.Connected);
            Assert.AreEqual(0, host.Rock.Helpers);
            Assert.IsNull(GameObject.Find("Peer"));
        }

        [UnityTest]
        public IEnumerator GuestAppliesHostAndLocalPoses()
        {
            yield return SceneManager.LoadSceneAsync("NetworkDemo");
            yield return null;
            var guest = Object.FindAnyObjectByType<NetworkDemo>();
            var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            try
            {
                guest.Join("127.0.0.1", ((IPEndPoint)server.LocalEndpoint).Port);
                float deadline = Time.realtimeSinceStartup + 5;
                while (!server.Pending() && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.IsTrue(server.Pending());
                using (var host = new TurtleLink(server.AcceptTcpClient()))
                {
                    host.Output[0] = TurtleLink.StateFrame;
                    host.Output[TurtleLink.RockProgress] = .4f;
                    host.Output[TurtleLink.RockHelpers] = 2;
                    host.Output[1] = -2;
                    host.Output[6] = 2;
                    while (!guest.Connected && Time.realtimeSinceStartup < deadline)
                    {
                        host.Send();
                        yield return null;
                    }
                    Assert.IsTrue(guest.Connected);
                    Assert.AreEqual(.4f, guest.Rock.Progress);
                    Assert.AreEqual(2, guest.Rock.Helpers);
                    Assert.AreEqual(-2f, GameObject.Find("Peer").transform.position.x, .01f);
                    Assert.AreEqual(2f, GameObject.Find("Turtle").transform.position.x, .01f);
                }
            }
            finally { server.Stop(); }
            yield return null;
        }
    }
}
