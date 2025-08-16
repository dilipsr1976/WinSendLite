using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace WinsendLite
{
    public class SenderOptions
    {
        public string InputPath { get; set; } = string.Empty;
        public string Address { get; set; } = "239.1.1.1";
        public int Port { get; set; } = 1234;
        public string LocalInterface { get; set; }
        public int Ttl { get; set; } = 16;
        public int PacketsPerDatagram { get; set; } = 7; // 1316 bytes
        public bool Loop { get; set; } = false;
        public long Bitrate { get; set; } = 2000000; // bits/sec
    }

    public class Sender
    {
        private readonly SenderOptions opt;
        private readonly Action<string> log;
        private bool running;

        const int TS_SIZE = 188;

        public Sender(SenderOptions options, Action<string> logger)
        {
            opt = options;
            log = logger;
        }

        public void Run()
        {
            running = true;
            try
            {
                var ep = new IPEndPoint(IPAddress.Parse(opt.Address), opt.Port);
                using (var udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.Ttl = (short)opt.Ttl;
                    udp.MulticastLoopback = false;

                    if (!string.IsNullOrEmpty(opt.LocalInterface))
                    {
                        if (IPAddress.TryParse(opt.LocalInterface, out var ifaceIp))
                        {
                            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, ifaceIp.GetAddressBytes());
                            udp.Client.Bind(new IPEndPoint(ifaceIp, 0));
                        }
                    }

                    do
                    {
                        using (var fs = new FileStream(opt.InputPath, FileMode.Open, FileAccess.Read))
                        {
                            SendFile(fs, udp, ep);
                        }
                    }
                    while (opt.Loop && running);
                }
            }
            catch (Exception ex)
            {
                log("ERROR: " + ex.Message);
            }
        }

        //private void SendFile(FileStream fs, UdpClient udp, IPEndPoint ep)
        //{
        //    var buf = new byte[opt.PacketsPerDatagram * TS_SIZE];
        //    long bytesSent = 0;
        //    var sw = Stopwatch.StartNew();
        //    var pacingSw = Stopwatch.StartNew();

        //    double packetIntervalMs = (opt.PacketsPerDatagram * TS_SIZE * 8.0) / opt.Bitrate * 1000.0;

        //    while (running)
        //    {
        //        int read = fs.Read(buf, 0, buf.Length);
        //        if (read == 0) break; // EOF

        //        udp.Send(buf, read, ep);
        //        bytesSent += read;

        //        // pacing
        //        Thread.Sleep((int)Math.Round(packetIntervalMs));

        //        if (sw.Elapsed.TotalSeconds >= 1.0)
        //        {
        //            double mbps = (bytesSent * 8.0) / 1_000_000.0 / sw.Elapsed.TotalSeconds;
        //            log($"[{DateTime.Now:HH:mm:ss}] Sent {bytesSent / 1024.0:F2} KiB, ~{mbps:F2} Mbps");
        //            sw.Restart();
        //            bytesSent = 0;
        //        }
        //    }
        //}
       // private const int TS_SIZE = 188;
        private const int UDP_PAYLOAD = 1316; // 7 TS packets (7 * 188)

        private void SendFile(FileStream fs, UdpClient udp, IPEndPoint ep)
        {
            var buf = new byte[UDP_PAYLOAD];
            long bytesSent = 0;
            var sw = Stopwatch.StartNew();
            var pacingSw = Stopwatch.StartNew();

            // Calculate how long each UDP packet should take based on target bitrate
            double packetIntervalMs = (UDP_PAYLOAD * 8.0) / opt.Bitrate * 1000.0;

            while (running)
            {
                int read = fs.Read(buf, 0, buf.Length);
                if (read == 0) break; // EOF

                udp.Send(buf, read, ep);
                bytesSent += read;

                // pacing
                if (packetIntervalMs > 0)
                {
                    Thread.Sleep((int)Math.Round(packetIntervalMs));
                }

                // log status every second
                if (sw.Elapsed.TotalSeconds >= 1.0)
                {
                    double mbps = (bytesSent * 8.0) / 1_000_000.0 / sw.Elapsed.TotalSeconds;
                    log($"[{DateTime.Now:HH:mm:ss}] Sent {bytesSent / 1024.0:F2} KiB, ~{mbps:F2} Mbps");
                    sw.Restart();
                    bytesSent = 0;
                }
            }
        }


        public void Stop() => running = false;
    }
}
