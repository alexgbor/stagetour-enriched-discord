using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace StageTourPresence
{
    /// <summary>
    /// Minimal client for the local Discord RPC socket (named pipe \\.\pipe\discord-ipc-N).
    ///
    /// Every frame is: int32 opcode (little endian) + int32 payload length + UTF-8 JSON payload.
    /// Opcodes: 0 handshake, 1 frame, 2 close, 3 ping, 4 pong.
    /// Setting an activity needs no OAuth: a handshake with the application's client id is enough.
    /// </summary>
    public sealed class DiscordIpcClient : IDisposable
    {
        const int OpHandshake = 0, OpFrame = 1, OpClose = 2, OpPing = 3, OpPong = 4;

        readonly string _clientId;
        readonly object _writeLock = new object();
        NamedPipeClientStream _pipe;
        Thread _reader;
        volatile bool _connected;

        public DiscordIpcClient(string clientId) { _clientId = clientId; }

        public bool IsConnected => _connected && _pipe != null && _pipe.IsConnected;

        /// <summary>Last error reported by Discord or by the pipe, for the tray status line.</summary>
        public string LastError { get; private set; }

        /// <summary>Tries discord-ipc-0..9 (several Discord builds can be running). Returns true once READY.</summary>
        public bool Connect()
        {
            Close();
            LastError = null;
            var existing = ListPipes();
            for (int i = 0; i < 10; i++)
            {
                if (existing != null && !existing.Contains("discord-ipc-" + i)) continue;
                NamedPipeClientStream pipe = null;
                try
                {
                    // Asynchronous (overlapped) so the reader thread's pending read does not block writes.
                    pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut, PipeOptions.Asynchronous);
                    pipe.Connect(250);
                    WriteFrame(pipe, OpHandshake, "{\"v\":1,\"client_id\":" + Json.Quote(_clientId) + "}");

                    // The first reply is either a READY dispatch or a close frame explaining what went wrong.
                    var reply = ReadFrame(pipe, out int op);
                    if (op == OpFrame && Json.FindStringField(reply, "evt") == "READY")
                    {
                        _pipe = pipe;
                        _connected = true;
                        LastError = null;
                        _reader = new Thread(ReadLoop) { IsBackground = true, Name = "discord-ipc-reader" };
                        _reader.Start();
                        AppLog.Write("Connected to Discord on discord-ipc-" + i);
                        return true;
                    }
                    LastError = Json.FindStringField(reply ?? "", "message") ?? ("Discord refused the connection (op " + op + ")");
                    AppLog.Write("Discord handshake failed on discord-ipc-" + i + ": " + reply);
                    pipe.Dispose();
                }
                catch (TimeoutException)
                {
                    pipe?.Dispose(); // no Discord on this pipe number
                }
                catch (Exception e)
                {
                    pipe?.Dispose();
                    LastError = e.Message;
                }
            }
            if (LastError == null) LastError = "Discord is not running";
            return false;
        }

        /// <summary>Names of the named pipes that exist right now, or null if they cannot be listed.</summary>
        static System.Collections.Generic.HashSet<string> ListPipes()
        {
            try
            {
                var set = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Directory.GetFiles(@"\\.\pipe\")) set.Add(Path.GetFileName(p));
                return set;
            }
            catch
            {
                return null; // just try every pipe number
            }
        }

        /// <summary>Sets (or, with null, clears) the activity shown on the user's profile.</summary>
        public bool SetActivity(Activity activity)
        {
            if (!IsConnected) return false;
            var payload = "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id +
                          ",\"activity\":" + (activity == null ? "null" : activity.ToJson()) +
                          "},\"nonce\":" + Json.Quote(Guid.NewGuid().ToString()) + "}";
            try
            {
                lock (_writeLock) WriteFrame(_pipe, OpFrame, payload);
                return true;
            }
            catch (Exception e)
            {
                LastError = e.Message;
                AppLog.Write("Lost connection to Discord: " + e.Message);
                Close();
                return false;
            }
        }

        void ReadLoop()
        {
            var pipe = _pipe;
            try
            {
                while (_connected && pipe.IsConnected)
                {
                    var json = ReadFrame(pipe, out int op);
                    if (json == null) break;
                    switch (op)
                    {
                        case OpPing:
                            lock (_writeLock) WriteFrame(pipe, OpPong, json);
                            break;
                        case OpClose:
                            LastError = Json.FindStringField(json, "message") ?? "Discord closed the connection";
                            AppLog.Write("Discord closed the connection: " + json);
                            _connected = false;
                            break;
                        case OpFrame:
                            if (Json.FindStringField(json, "evt") == "ERROR")
                            {
                                LastError = Json.FindStringField(json, "message");
                                AppLog.Write("Discord rejected an update: " + json);
                            }
                            break;
                    }
                }
            }
            catch (Exception e)
            {
                if (_connected) AppLog.Write("Discord connection ended: " + e.Message);
            }
            _connected = false;
        }

        static void WriteFrame(Stream s, int op, string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var frame = new byte[8 + body.Length];
            BitConverter.GetBytes(op).CopyTo(frame, 0);
            BitConverter.GetBytes(body.Length).CopyTo(frame, 4);
            body.CopyTo(frame, 8);
            s.Write(frame, 0, frame.Length);
            s.Flush();
        }

        static string ReadFrame(Stream s, out int op)
        {
            op = -1;
            var header = ReadExactly(s, 8);
            if (header == null) return null;
            op = BitConverter.ToInt32(header, 0);
            int len = BitConverter.ToInt32(header, 4);
            if (len < 0 || len > 1 << 20) return null;
            var body = ReadExactly(s, len);
            return body == null ? null : Encoding.UTF8.GetString(body);
        }

        static byte[] ReadExactly(Stream s, int count)
        {
            var buf = new byte[count];
            int got = 0;
            while (got < count)
            {
                int n = s.Read(buf, got, count - got);
                if (n <= 0) return null;
                got += n;
            }
            return buf;
        }

        public void Close()
        {
            _connected = false;
            var pipe = _pipe;
            _pipe = null;
            if (pipe != null)
            {
                try { pipe.Dispose(); } catch { }
            }
        }

        public void Dispose() => Close();
    }
}
