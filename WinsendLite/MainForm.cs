using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.IO;

namespace WinsendLite
{
    public partial class Form1 : Form
    {
        private Sender sender;

        public Form1()
        {
            InitializeComponent();
        }

        private async void btnStart_Click(object sender, EventArgs e)
        {
            if (this.sender != null)
            {
                MessageBox.Show("Already running");
                return;
            }

            var options = new SenderOptions
            {
                InputPath = txtFile.Text,
                Address = txtAddress.Text,
                Port = int.Parse(txtPort.Text),
                LocalInterface = cmbLocalInterface.Text,
                Ttl = (int)numTtl.Value,
                PacketsPerDatagram = (int)numPkt.Value,
                Loop = chkLoop.Checked,
                //UsePcrPacing = radioPCR.Checked,
                Bitrate = long.Parse(txtBitrate.Text) * 1000000
            };

            this.sender = new Sender(options, UpdateLog);

            btnStart.Enabled = false;
            btnStop.Enabled = true;

            await Task.Run(() => this.sender.Run());
        }

        private void btnStop_Click(object sender, EventArgs e)
        {
            this.sender?.Stop();
            this.sender = null;
            btnStart.Enabled = true;
            btnStop.Enabled = false;
        }

        private void btnBrowse_Click(object sender, EventArgs e)
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Filter = "Transport Stream (*.ts)|*.ts|All files (*.*)|*.*";
                if (ofd.ShowDialog() == DialogResult.OK)
                    txtFile.Text = ofd.FileName;
            }
        }

        private void Form1_Load(object sender, EventArgs e)
        {
            LoadNetworkInterfaces();
        }
        private void LoadNetworkInterfaces()
        {
            cmbLocalInterface.Items.Clear();

            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus == OperationalStatus.Up)
                {
                    IPInterfaceProperties ipProps = ni.GetIPProperties();
                    foreach (UnicastIPAddressInformation addr in ipProps.UnicastAddresses)
                    {
                        // Only list IPv4 addresses
                        if (addr.Address.AddressFamily == AddressFamily.InterNetwork)
                        {
                            //string entry = string.Format("{0} - {1}", ni.Name, addr.Address.ToString());
                            cmbLocalInterface.Items.Add(addr.Address.ToString());
                        }
                    }
                }
            }

            if (cmbLocalInterface.Items.Count > 0)
            {
                cmbLocalInterface.SelectedIndex = 0; // auto-select first entry
            }
        }

        // Sender loop for TS file over UDP (1316 bytes = 7x188 TS packets per datagram)
        private void SendTsFile(string filePath, string multicastAddress, int port, int ttl)
        {
            using (var udpClient = new UdpClient())
            {
                udpClient.Ttl = (short)ttl;
                udpClient.JoinMulticastGroup(IPAddress.Parse(multicastAddress));

                IPEndPoint remoteEP = new IPEndPoint(IPAddress.Parse(multicastAddress), port);

                byte[] buffer = new byte[1316]; // 7 TS packets (7 x 188 bytes)
                int bytesRead;

                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read))
                {
                    while ((bytesRead = fs.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        // If the file ends and we get less than 1316 bytes,
                        // just send what we have
                        udpClient.Send(buffer, bytesRead, remoteEP);

                        // Optional: pacing (to avoid flooding the network)
                        // ~3.7 Mbps per DVB TS => adjust sleep for bitrate control
                        System.Threading.Thread.Sleep(1);
                    }
                }
            }
        }


        private void UpdateLog(string msg)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string>(UpdateLog), msg);
                return;
            }
            txtLog.AppendText(msg + Environment.NewLine);
        }
    }
}
