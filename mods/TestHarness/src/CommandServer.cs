using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace TestHarness
{
    // Loopback-only TCP server. Protocol: one JSON object per line each way. Request {"id":1,"cmd":"status",...};
    // response {"id":1,"ok":true,"frame":..,"data":{..}} or {"id":1,"ok":false,"error":".."}. One client at a time,
    // one command at a time: the network thread hands each request to the main thread (Commands.Enqueue) and blocks
    // until the main thread has an answer, so commands never touch the game off the main thread.
    internal sealed class CommandServer
    {
        private readonly int _port;
        private readonly Commands _commands;
        private TcpListener _listener;
        private Thread _thread;
        private volatile bool _stopping;

        public CommandServer(int port, Commands commands)
        {
            _port = port;
            _commands = commands;
        }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();
            _thread = new Thread(Run) { IsBackground = true, Name = "TestHarness server" };
            _thread.Start();
            Debug.Log($"{Harness.Prefix} Listening on 127.0.0.1:{_port}");
        }

        public void Stop()
        {
            _stopping = true;
            try
            {
                _listener?.Stop();
            }
            catch (SocketException)
            {
                // Already closed.
            }
        }

        private void Run()
        {
            while (!_stopping)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    return;
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                try
                {
                    Serve(client);
                }
                catch (IOException)
                {
                    // Client went away.
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"{Harness.Prefix} Client error: {e.Message}");
                }
                finally
                {
                    client.Close();
                }
            }
        }

        private void Serve(TcpClient client)
        {
            client.NoDelay = true;
            using (NetworkStream stream = client.GetStream())
            using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false)))
            using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" })
            {
                string line;
                while (!_stopping && (line = reader.ReadLine()) != null)
                {
                    if (line.Trim().Length == 0)
                    {
                        continue;
                    }
                    JObject request;
                    try
                    {
                        request = JObject.Parse(line);
                    }
                    catch (JsonException e)
                    {
                        writer.WriteLine(new JObject { ["ok"] = false, ["error"] = "bad json: " + e.Message }.ToString(Formatting.None));
                        continue;
                    }
                    PendingCommand pending = _commands.Enqueue(request);
                    pending.Done.Wait();
                    writer.WriteLine(pending.Response.ToString(Formatting.None));
                }
            }
        }
    }

    internal sealed class PendingCommand
    {
        public JObject Request;
        public JObject Response;
        public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
    }
}
