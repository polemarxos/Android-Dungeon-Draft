using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace DungeonDraft
{
    /// <summary>
    /// A small MQTT 3.1.1 client (QoS 0, retained messages, last will) over plain TCP, for the board-games broker.
    /// Reading runs on a background thread; messages are queued and handed out on the main thread by Poll().
    /// </summary>
    public class MiniMqtt
    {
        TcpClient tcp;
        NetworkStream stream;
        Thread reader;
        readonly object sendLock = new object();
        readonly ConcurrentQueue<(string topic, string payload)> inbox = new ConcurrentQueue<(string, string)>();
        readonly HashSet<string> subs = new HashSet<string>();
        volatile bool connected;
        DateTime lastSend = DateTime.UtcNow;
        ushort packetId = 1;
        public string error;
        public bool Connected => connected;

        public string Host = "boardgamesagk.duckdns.org";
        public int Port = 1884;
        public string ClientId;
        public string WillTopic, WillPayload;

        /// <summary>Connects (blocking, call off the main thread or accept a short hitch). Returns false on failure.</summary>
        public bool Connect(int timeoutMs = 6000)
        {
            try
            {
                Close();
                tcp = new TcpClient { NoDelay = true, ReceiveTimeout = 0, SendTimeout = 8000 };
                var ar = tcp.BeginConnect(Host, Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) { error = "Server not reachable"; Close(); return false; }
                tcp.EndConnect(ar);
                stream = tcp.GetStream();
                // CONNECT
                var body = new List<byte>();
                Str(body, "MQTT");
                body.Add(4);                                   // protocol level 3.1.1
                byte flags = 0x02;                             // clean session
                if (WillTopic != null) flags |= 0x04;          // will, QoS 0, not retained
                body.Add(flags);
                body.Add(0); body.Add(60);                     // keep alive 60 s
                Str(body, ClientId ?? ("dd" + Guid.NewGuid().ToString("N").Substring(0, 12)));
                if (WillTopic != null) { Str(body, WillTopic); Bin(body, Encoding.UTF8.GetBytes(WillPayload ?? "")); }
                Send(0x10, body);
                // CONNACK
                stream.ReadTimeout = timeoutMs;
                int t = stream.ReadByte();
                int len = ReadLen();
                var ack = ReadBytes(len);
                stream.ReadTimeout = Timeout.Infinite;
                if (t != 0x20 || ack.Length < 2 || ack[1] != 0) { error = "Server refused the connection"; Close(); return false; }
                connected = true;
                reader = new Thread(ReadLoop) { IsBackground = true, Name = "mqtt" };
                reader.Start();
                foreach (var s in subs) SendSubscribe(s);
                return true;
            }
            catch (Exception e) { error = e.Message; Close(); return false; }
        }

        /// <summary>Waits a moment for the reader thread to finish after Close (used when the game quits).</summary>
        public void Join(int ms)
        {
            var r = reader;
            if (r != null && r.IsAlive && r != Thread.CurrentThread) r.Join(ms);
        }

        public void Close()
        {
            connected = false;
            try { if (stream != null) { lock (sendLock) { stream.WriteByte(0xE0); stream.WriteByte(0); } } } catch { }
            try { stream?.Close(); } catch { }
            try { tcp?.Close(); } catch { }
            stream = null; tcp = null;
        }

        public void Subscribe(string topic)
        {
            subs.Add(topic);
            if (connected) SendSubscribe(topic);
        }

        public void Unsubscribe(string topic)
        {
            subs.Remove(topic);
            if (!connected) return;
            var body = new List<byte>();
            ushort id = packetId++;
            body.Add((byte)(id >> 8)); body.Add((byte)id);
            Str(body, topic);
            SafeSend(0xA2, body);
        }

        public bool Publish(string topic, string payload, bool retain = false)
        {
            if (!connected) return false;
            var body = new List<byte>();
            Str(body, topic);
            body.AddRange(Encoding.UTF8.GetBytes(payload ?? ""));
            return SafeSend((byte)(0x30 | (retain ? 1 : 0)), body);
        }

        /// <summary>Main thread: next received message, if any. Also keeps the connection alive.</summary>
        public bool Poll(out string topic, out string payload)
        {
            if (connected && (DateTime.UtcNow - lastSend).TotalSeconds > 25) SafeSend(0xC0, new List<byte>());
            if (inbox.TryDequeue(out var m)) { topic = m.topic; payload = m.payload; return true; }
            topic = payload = null;
            return false;
        }

        void SendSubscribe(string topic)
        {
            var body = new List<byte>();
            ushort id = packetId++;
            body.Add((byte)(id >> 8)); body.Add((byte)id);
            Str(body, topic);
            body.Add(0);                                       // QoS 0
            SafeSend(0x82, body);
        }

        bool SafeSend(byte header, List<byte> body)
        {
            try { Send(header, body); return true; }
            catch (Exception e) { error = e.Message; connected = false; return false; }
        }

        void Send(byte header, List<byte> body)
        {
            var pkt = new List<byte> { header };
            int len = body.Count;
            do { byte d = (byte)(len % 128); len /= 128; if (len > 0) d |= 0x80; pkt.Add(d); } while (len > 0);
            pkt.AddRange(body);
            var arr = pkt.ToArray();
            lock (sendLock) { stream.Write(arr, 0, arr.Length); stream.Flush(); }
            lastSend = DateTime.UtcNow;
        }

        void ReadLoop()
        {
            try
            {
                while (connected)
                {
                    int h = stream.ReadByte();
                    if (h < 0) break;
                    int len = ReadLen();
                    var data = ReadBytes(len);
                    if ((h & 0xF0) == 0x30)
                    {
                        int tl = (data[0] << 8) | data[1];
                        string topic = Encoding.UTF8.GetString(data, 2, tl);
                        int off = 2 + tl + (((h >> 1) & 3) > 0 ? 2 : 0);
                        string payload = Encoding.UTF8.GetString(data, off, data.Length - off);
                        inbox.Enqueue((topic, payload));
                    }
                }
            }
            catch (Exception e) { if (connected) error = e.Message; }   // includes a socket closed by Close(): just stop
            connected = false;
        }

        int ReadLen()
        {
            int mul = 1, val = 0, b;
            do { b = stream.ReadByte(); if (b < 0) throw new Exception("closed"); val += (b & 127) * mul; mul *= 128; } while ((b & 128) != 0);
            return val;
        }

        byte[] ReadBytes(int n)
        {
            var buf = new byte[n];
            int got = 0;
            while (got < n) { int r = stream.Read(buf, got, n - got); if (r <= 0) throw new Exception("closed"); got += r; }
            return buf;
        }

        static void Str(List<byte> b, string s) => Bin(b, Encoding.UTF8.GetBytes(s));
        static void Bin(List<byte> b, byte[] d) { b.Add((byte)(d.Length >> 8)); b.Add((byte)d.Length); b.AddRange(d); }
    }
}
