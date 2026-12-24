using System;
using System.IO;
using System.Net.Sockets;

namespace TurtleLife.Networking
{
    // One fixed-size frame per update. Keep partial TCP frames across Unity frames.
    public sealed class TurtleLink : IDisposable
    {
        private readonly TcpClient client;
        private readonly Socket socket;
        public const int CommandFrame = 201, StateFrame = 202;
        public const int Interact = 7, RockProgress = 11, RockHelpers = 12;
        private const int Fields = 13, FrameSize = Fields * sizeof(float);
        private readonly byte[] incoming = new byte[FrameSize];
        private readonly byte[] outgoing = new byte[FrameSize];
        private int received, sent = FrameSize;
        public readonly float[] Input = new float[Fields];
        public readonly float[] Output = new float[Fields];

        public TurtleLink(TcpClient connection)
        {
            client = connection;
            socket = client.Client;
            socket.NoDelay = true;
            socket.Blocking = false;
        }

        public bool Receive()
        {
            if (!socket.Poll(0, SelectMode.SelectRead)) return false;
            int count = socket.Receive(incoming, received, incoming.Length - received, SocketFlags.None);
            if (count == 0) throw new EndOfStreamException();
            received += count;
            if (received < incoming.Length) return false;
            received = 0;
            Buffer.BlockCopy(incoming, 0, Input, 0, incoming.Length);
            foreach (float value in Input)
                if (float.IsNaN(value) || Math.Abs(value) > 10000) throw new InvalidDataException();
            return true;
        }


        public bool Send()
        {
            if (!socket.Poll(0, SelectMode.SelectWrite)) return false;
            bool accepted = sent == outgoing.Length;
            if (accepted)
            {
                Buffer.BlockCopy(Output, 0, outgoing, 0, outgoing.Length);
                sent = 0;
            }
            sent += socket.Send(outgoing, sent, outgoing.Length - sent, SocketFlags.None);
            return accepted;
        }

        public void Dispose() => client.Close();
    }
}
