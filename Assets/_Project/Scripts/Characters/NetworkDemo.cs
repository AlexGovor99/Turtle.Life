using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using TurtleLife.Characters;

namespace TurtleLife.Networking
{
    public sealed class NetworkDemo : MonoBehaviour
    {
        public const int Port = 7777;
        [SerializeField] private TurtleMotor turtle;
        private TurtleMotor other;
        private TurtleInput input;
        private TurtleControls controls;
        private TurtleCamera view;
        private Vector3 origin;
        private TcpListener listener;
        private TcpClient connecting;
        private Task connect;
        private TurtleLink link;
        private string address = "127.0.0.1", status = "";
        private float lastPacket, nextSend;
        private bool reset, ready, previousBackground;
        private TurtleCommand remote;
        private Vector3 remoteForward;
        private bool Host => listener != null;
        private bool Busy => Host || connecting != null || link != null;
        public bool Connected => ready;
        public CooperativeRock Rock { get; private set; }
        private string interactKeys;

        private void Start()
        {
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            origin = turtle.transform.position;
            input = turtle.GetComponent<TurtleInput>();
            controls = turtle.GetComponent<TurtleControls>();
            Rock = CooperativeRock.Create(transform, turtle.transform.Find("Shell").GetComponent<Renderer>().sharedMaterial);
            interactKeys = controls.Interact.GetBindingDisplayString(0) + " / " + controls.Interact.GetBindingDisplayString(1);
            view = Camera.main.GetComponent<TurtleCamera>();
            input.enabled = false;
            turtle.GetComponent<TurtleRecovery>().enabled = false;
            other = Instantiate(turtle, origin, Quaternion.identity);
            other.name = "Peer";
            other.GetComponent<TurtleControls>().enabled = false;
            Menu("");
        }

        private void Menu(string reason)
        {
            Close();
            status = reason;
            view.enabled = false;
            controls.enabled = false;
            other.gameObject.SetActive(false);
            turtle.Teleport(origin);
            turtle.GetComponent<TurtlePresentation>().NetworkSpeed = 0;
            reset = ready = false;
            remote = default;
            Rock.Apply(0, 0);
        }

        private void Close()
        {
            listener?.Stop();
            listener = null;
            connecting?.Close();
            connecting = null;
            connect = null;
            link?.Dispose();
            link = null;
        }

        private void OnDestroy()
        {
            Close();
            Application.runInBackground = previousBackground;
        }

        public int ListeningPort => listener == null ? 0 : ((IPEndPoint)listener.LocalEndpoint).Port;

        public void StartHost(IPAddress bind, int port = Port)
        {
            if (Busy) return;
            try
            {
                listener = new TcpListener(bind, port);
                listener.Start(1);
                status = $"Waiting for player 2 | TCP {ListeningPort}";
            }
            catch (SocketException e) { Menu(e.Message); }
        }

        public void Join(string ip, int port = Port)
        {
            if (Busy) return;
            if (!IPAddress.TryParse(ip, out IPAddress target) || target.AddressFamily != AddressFamily.InterNetwork)
            {
                status = "Enter an IPv4 address";
                return;
            }
            try
            {
                connecting = new TcpClient();
                connect = connecting.ConnectAsync(target, port);
                lastPacket = Time.realtimeSinceStartup;
                status = "Connecting...";
            }
            catch (SocketException e) { Menu(e.Message); }
        }

        private void Attach(TcpClient peer)
        {
            try { link = new TurtleLink(peer); }
            catch { peer.Close(); throw; }
            lastPacket = Time.realtimeSinceStartup;
            nextSend = 0;
        }

        private void Spawn(TurtleMotor actor, bool first)
        {
            actor.gameObject.SetActive(true);
            actor.Teleport(StartPoint(first));
            actor.transform.rotation = Quaternion.identity;
            actor.GetComponent<CharacterController>().enabled = Host;
            actor.GetComponent<TurtlePresentation>().NetworkSpeed = Host ? (float?)null : 0f;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", first ? new Color(.15f,.8f,.35f) : new Color(1f,.42f,.08f));
            actor.transform.Find("Shell").GetComponent<Renderer>().SetPropertyBlock(tint);
        }

        private Vector3 StartPoint(bool first) => origin + Vector3.right * (first ? -1 : 1);

        private void Respawn(bool first)
        {
            var actor = first ? turtle : other;
            var partner = first ? other : turtle;
            Vector3 point = StartPoint(first);
            Vector3 offset = partner.transform.position - point;
            offset.y = 0;
            // Both start slots are on clear ground, two metres apart.
            if (offset.sqrMagnitude < 1f) point = StartPoint(!first);
            actor.Teleport(point);
        }

        private void Update()
        {
            if (!Busy) return;
            try { Pump(); }
            catch (InvalidDataException) { Menu("Invalid data or incompatible game version"); }
            catch (SocketException e) { Menu(e.Message); }
            catch (IOException) { Menu("Connection closed"); }
        }

        private void Pump()
        {
            float now = Time.realtimeSinceStartup;
            if (Host && listener.Pending())
            {
                var peer = listener.AcceptTcpClient();
                if (link != null) peer.Close();
                else Attach(peer);
            }
            if (connect != null && connect.IsCompleted)
            {
                connect.GetAwaiter().GetResult();
                Attach(connecting);
                connecting = null;
                connect = null;
            }
            if ((link != null || connecting != null) && now - lastPacket > 8)
            {
                Menu("Connection timed out");
                return;
            }
            if (link == null) return;

            for (int i = 0; i < 16 && link.Receive(); i++)
            {
                var data = link.Input;
                if (data[0] != (Host ? TurtleLink.CommandFrame : TurtleLink.StateFrame)) throw new InvalidDataException();
                lastPacket = now;
                if (!ready)
                {
                    Spawn(turtle, Host);
                    Spawn(other, !Host);
                    controls.enabled = view.enabled = ready = true;
                }
                if (Host)
                {
                    remote.Move = new Vector2(data[1], data[2]);
                    remote.Vertical = data[3];
                    remote.Interact = data[TurtleLink.Interact] == 1;
                    remoteForward = new Vector3(data[4], 0, data[5]);
                    if (data[6] == 1) Respawn(false);
                }
            }

            if (ready && Cursor.lockState != CursorLockMode.Locked)
            {
                view.enabled = false;
                // Mouse clicks belong to the menu. The disabled camera cannot handle pad resume.
                if (controls.CaptureCursor.WasPressedThisFrame() &&
                    controls.CaptureCursor.activeControl?.device is Gamepad)
                    view.enabled = true;
            }
            var command = input.ReadCommand();
            reset |= ready && Cursor.lockState == CursorLockMode.Locked && controls.Respawn.WasPressedThisFrame();
            var output = link.Output;
            if (Host)
            {
                if (!ready) return;
                if (reset || turtle.transform.position.y < -8) Respawn(true);
                reset = false;
                if (other.transform.position.y < -8) Respawn(false);
                turtle.Tick(command, input.Forward, Time.deltaTime);
                var guest = now - lastPacket < .35f ? remote : default;
                other.Tick(guest, remoteForward, Time.deltaTime);
                Rock.Step(turtle.transform.position, command.Interact,
                    other.transform.position, guest.Interact, Time.deltaTime);
                output[0] = TurtleLink.StateFrame;
                output[TurtleLink.RockProgress] = Rock.Progress;
                output[TurtleLink.RockHelpers] = Rock.Helpers;
                WritePose(turtle, 1);
                WritePose(other, 6);
            }
            else
            {
                if (ready)
                {
                    ApplyPose(other, 1);
                    ApplyPose(turtle, 6);
                    Rock.Apply(link.Input[TurtleLink.RockProgress], (int)link.Input[TurtleLink.RockHelpers]);
                }
                output[0] = TurtleLink.CommandFrame;
                output[TurtleLink.Interact] = command.Interact ? 1 : 0;
                output[1] = command.Move.x;
                output[2] = command.Move.y;
                output[3] = command.Vertical;
                output[4] = input.Forward.x;
                output[5] = input.Forward.z;
                output[6] = reset ? 1 : 0;
            }
            if (now >= nextSend && link.Send())
            {
                reset = false;
                nextSend = now + 1f / 30;
            }
        }

        private void WritePose(TurtleMotor actor, int offset)
        {
            var data = link.Output;
            var p = actor.transform.position;
            data[offset] = p.x;
            data[offset+1] = p.y;
            data[offset+2] = p.z;
            data[offset+3] = actor.transform.eulerAngles.y;
            data[offset+4] = actor.Mode == TurtleMovementMode.Water ? actor.ActualVelocity.magnitude : actor.Speed;
        }

        private void ApplyPose(TurtleMotor actor, int offset)
        {
            var data = link.Input;
            var p = new Vector3(data[offset], data[offset+1], data[offset+2]);
            var t = actor.transform;
            float blend = (p-t.position).sqrMagnitude > 2 ? 1 : 1 - Mathf.Exp(-30 * Time.deltaTime);
            t.SetPositionAndRotation(Vector3.Lerp(t.position, p, blend),
                Quaternion.Slerp(t.rotation, Quaternion.Euler(0, data[offset+3], 0), blend));
            actor.GetComponent<TurtlePresentation>().NetworkSpeed = data[offset+4];
        }

        private void DrawRockPrompt()
        {
            string hint = Rock.Finished ? "Проход открыт! Спускайтесь в воду" :
                Rock.Released ? "Камень катится!" :
                !Rock.InReach(turtle.transform.position) ? "Подойдите к камню у спуска" :
                (Rock.Helpers & (Host ? CooperativeRock.Green : CooperativeRock.Orange)) == 0 ?
                    $"Удерживайте {interactKeys}, чтобы толкать" :
                Rock.Helpers == 3 ? "Толкайте вместе!" : "Ждём напарника. Держите кнопку";
            float width = Mathf.Min(440, Screen.width - 16);
            float x = (Screen.width - width) / 2, y = Screen.height - 98;
            GUI.Box(new Rect(x, y, width, 78), hint);
            if (Rock.Released) return;
            string green = (Rock.Helpers & CooperativeRock.Green) != 0 ? "✓" : "–";
            string orange = (Rock.Helpers & CooperativeRock.Orange) != 0 ? "✓" : "–";
            int count = Rock.Helpers == 3 ? 2 : Rock.Helpers == 0 ? 0 : 1;
            GUI.Box(new Rect(x+8,y+26,width-16,24), $"Зелёный {green}    Оранжевый {orange}    {count}/2    {Rock.Progress:P0}");
            var old = GUI.color;
            GUI.color = new Color(.36f,.91f,.64f);
            GUI.DrawTexture(new Rect(x+12,y+59,(width-24)*Rock.Progress,6), Texture2D.whiteTexture);
            GUI.color = old;
        }

        private void OnGUI()
        {
            if (ready && Cursor.lockState == CursorLockMode.Locked)
            {
                GUI.Box(new Rect(12,12,340,28), (Host ? "Host | Green" : "Guest | Orange") + "   2/2   |   Esc: menu");
                DrawRockPrompt();
                return;
            }
            GUILayout.BeginArea(new Rect(Screen.width/2f-180, Screen.height/2f-115,360,230), GUI.skin.box);
            GUILayout.Label("TURTLE.LIFE     /     CO-OP");
            GUILayout.Label(ready ? "WASD move   Space / Ctrl swim   R reset" : status);
            if (!Busy)
            {
                if (GUILayout.Button("Host LAN game", GUILayout.Height(36))) StartHost(IPAddress.Any);
                GUILayout.Label("Host IPv4 address");
                address = GUILayout.TextField(address, 15);
                if (GUILayout.Button("Join game", GUILayout.Height(36))) Join(address);
            }
            else
            {
                if (ready && GUILayout.Button("Resume (Gamepad A)", GUILayout.Height(36))) view.enabled = true;
                if (GUILayout.Button("Disconnect", GUILayout.Height(36))) Menu("");
            }
            GUILayout.EndArea();
        }
    }
}
