using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GitHubFast
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class MainForm : Form
    {
        private const string StartMarker = "# === GitHubFast Start ===";
        private const string EndMarker = "# === GitHubFast End ===";

        private static readonly string[] WebDomains = {
            "github.com",
            "api.github.com",
            "codeload.github.com",
            "gist.github.com"
        };

        private static readonly string[] ContentDomains = {
            "raw.githubusercontent.com",
            "objects.githubusercontent.com",
            "avatars.githubusercontent.com",
            "camo.githubusercontent.com",
            "github.io"
        };

        private static readonly string[] WebPool = {
            "140.82.112.3",
            "140.82.113.3",
            "140.82.114.3",
            "140.82.112.4",
            "140.82.113.4",
            "140.82.114.4"
        };

        private static readonly string[] ContentPool = {
            "185.199.108.133",
            "185.199.109.133",
            "185.199.110.133",
            "185.199.111.133",
            "199.232.133.133"
        };

        private readonly Label statusLabel;
        private readonly Label ipLabel;
        private readonly Label noteLabel;
        private readonly Button btnAccel;
        private readonly Button btnRestore;
        private readonly Button btnOpen;
        private readonly TextBox logBox;

        private string HostsPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts"); }
        }

        private string BackupPath
        {
            get { return HostsPath + ".ghfast.bak"; }
        }

        public MainForm()
        {
            Text = "GitHub 直达小工具";
            Width = 480;
            Height = 420;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);

            statusLabel = new Label();
            statusLabel.Left = 16;
            statusLabel.Top = 16;
            statusLabel.Width = 440;
            statusLabel.Height = 22;
            statusLabel.Text = "状态：读取中…";

            ipLabel = new Label();
            ipLabel.Left = 16;
            ipLabel.Top = 44;
            ipLabel.Width = 440;
            ipLabel.Height = 22;
            ipLabel.Text = "";

            noteLabel = new Label();
            noteLabel.Left = 16;
            noteLabel.Top = 74;
            noteLabel.Width = 440;
            noteLabel.Height = 18;
            noteLabel.ForeColor = Color.Gray;
            noteLabel.Text = "仅修改本机 hosts，不安装后台服务；点“还原”即可恢复原样。";

            btnAccel = new Button();
            btnAccel.Left = 16;
            btnAccel.Top = 104;
            btnAccel.Width = 130;
            btnAccel.Height = 32;
            btnAccel.Text = "一键加速";
            btnAccel.Click += delegate { DoAccel(); };

            btnRestore = new Button();
            btnRestore.Left = 156;
            btnRestore.Top = 104;
            btnRestore.Width = 130;
            btnRestore.Height = 32;
            btnRestore.Text = "还原 hosts";
            btnRestore.Click += delegate { DoRestore(); };

            btnOpen = new Button();
            btnOpen.Left = 296;
            btnOpen.Top = 104;
            btnOpen.Width = 130;
            btnOpen.Height = 32;
            btnOpen.Text = "打开 GitHub";
            btnOpen.Click += delegate { OpenUrl("https://github.com"); };

            logBox = new TextBox();
            logBox.Left = 16;
            logBox.Top = 150;
            logBox.Width = 440;
            logBox.Height = 220;
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.ScrollBars = ScrollBars.Vertical;
            logBox.BackColor = Color.White;

            Controls.Add(statusLabel);
            Controls.Add(ipLabel);
            Controls.Add(noteLabel);
            Controls.Add(btnAccel);
            Controls.Add(btnRestore);
            Controls.Add(btnOpen);
            Controls.Add(logBox);

            Load += delegate { RefreshStatus(); };
        }

        private static bool IsAdmin()
        {
            WindowsIdentity identity = WindowsIdentity.GetCurrent();
            WindowsPrincipal principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }

        private void Log(string message)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(delegate { Log(message); }));
                return;
            }
            logBox.AppendText(message + Environment.NewLine);
        }

        private void SetStatus(string text)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(delegate { SetStatus(text); }));
                return;
            }
            statusLabel.Text = text;
        }

        private void SetIpLabel(string text)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(delegate { SetIpLabel(text); }));
                return;
            }
            ipLabel.Text = text;
        }

        private void RefreshStatus()
        {
            try
            {
                string content = File.ReadAllText(HostsPath);
                bool on = content.Contains(StartMarker);
                if (on)
                {
                    SetStatus("状态：已加速（hosts 已写入优选 IP）");
                    string webIp = null;
                    string conIp = null;
                    string[] lines = content.Split('\n');
                    foreach (string raw in lines)
                    {
                        string line = raw.TrimEnd('\r').Trim();
                        if (line.Length == 0 || line.StartsWith("#")) continue;
                        string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2)
                        {
                            if (Array.IndexOf(WebDomains, parts[1]) >= 0) webIp = parts[0];
                            if (Array.IndexOf(ContentDomains, parts[1]) >= 0) conIp = parts[0];
                        }
                    }
                    SetIpLabel("当前 IP：Web " + (webIp ?? "-") + " ｜ 内容 " + (conIp ?? "-"));
                }
                else
                {
                    SetStatus("状态：未加速（hosts 为原始状态）");
                    SetIpLabel("");
                }
            }
            catch (Exception ex)
            {
                SetStatus("状态：读取 hosts 失败：" + ex.Message);
            }
        }

        private void DoAccel()
        {
            if (!IsAdmin())
            {
                Log("需要管理员权限修改 hosts，正在请求提升…");
                RelaunchElevated();
                return;
            }

            btnAccel.Enabled = false;
            btnRestore.Enabled = false;

            Thread worker = new Thread(delegate()
            {
                try
                {
                    Log("正在测试候选 IP 延迟（TCP 443，超时 1.5s）…");
                    long webMs;
                    long conMs;
                    string webIp = PickBest(WebPool, out webMs);
                    string conIp = PickBest(ContentPool, out conMs);

                    if (webIp == null && conIp == null)
                    {
                        Log("候选 IP 均不可达，未写入 hosts。请检查网络后重试。");
                        return;
                    }

                    Log("Web 段最优：" + (webIp ?? "无") + (webIp != null ? "（" + webMs + "ms）" : ""));
                    Log("内容段最优：" + (conIp ?? "无") + (conIp != null ? "（" + conMs + "ms）" : ""));

                    if (!File.Exists(BackupPath))
                    {
                        File.Copy(HostsPath, BackupPath, false);
                        Log("已备份原始 hosts：" + BackupPath);
                    }

                    string content = StripBlock(File.ReadAllText(HostsPath));
                    StringBuilder sb = new StringBuilder(content.TrimEnd());
                    sb.AppendLine();
                    sb.AppendLine(StartMarker);
                    sb.AppendLine("# GitHubFast 自动生成，点击“还原”可完整移除");
                    if (webIp != null)
                    {
                        foreach (string d in WebDomains) sb.AppendLine(webIp + " " + d);
                    }
                    if (conIp != null)
                    {
                        foreach (string d in ContentDomains) sb.AppendLine(conIp + " " + d);
                    }
                    sb.AppendLine(EndMarker);

                    File.WriteAllText(HostsPath, sb.ToString(), new UTF8Encoding(false));
                    FlushDns();
                    Log("hosts 已更新，DNS 缓存已刷新。");
                    Invoke(new Action(delegate { RefreshStatus(); }));
                }
                catch (Exception ex)
                {
                    Log("加速失败：" + ex.Message);
                }
                finally
                {
                    Invoke(new Action(delegate
                    {
                        btnAccel.Enabled = true;
                        btnRestore.Enabled = true;
                    }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void DoRestore()
        {
            if (!IsAdmin())
            {
                Log("需要管理员权限修改 hosts，正在请求提升…");
                RelaunchElevated();
                return;
            }

            btnRestore.Enabled = false;

            Thread worker = new Thread(delegate()
            {
                try
                {
                    string content = StripBlock(File.ReadAllText(HostsPath));
                    File.WriteAllText(HostsPath, content, new UTF8Encoding(false));
                    FlushDns();
                    Log("已还原 hosts，移除全部加速记录。");
                    Invoke(new Action(delegate { RefreshStatus(); }));
                }
                catch (Exception ex)
                {
                    Log("还原失败：" + ex.Message);
                }
                finally
                {
                    Invoke(new Action(delegate { btnRestore.Enabled = true; }));
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private static string StripBlock(string content)
        {
            string[] lines = content.Split('\n');
            StringBuilder sb = new StringBuilder();
            bool inBlock = false;
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd('\r');
                if (line.Trim() == StartMarker) { inBlock = true; continue; }
                if (line.Trim() == EndMarker) { inBlock = false; continue; }
                if (!inBlock) sb.AppendLine(line);
            }
            return sb.ToString();
        }

        private static string PickBest(string[] pool, out long bestMs)
        {
            bestMs = -1;
            string best = null;
            long b = long.MaxValue;
            foreach (string ip in pool)
            {
                long? ms = TestIp(ip, 443, 1500);
                if (ms.HasValue && ms.Value < b)
                {
                    b = ms.Value;
                    best = ip;
                }
            }
            if (best != null) bestMs = b;
            return best;
        }

        private static long? TestIp(string ip, int port, int timeoutMs)
        {
            TcpClient client = null;
            try
            {
                client = new TcpClient();
                Stopwatch sw = Stopwatch.StartNew();
                IAsyncResult ar = client.BeginConnect(ip, port, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                if (!ok)
                {
                    client.Close();
                    return null;
                }
                client.EndConnect(ar);
                sw.Stop();
                return sw.ElapsedMilliseconds;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (client != null) client.Close();
            }
        }

        private static void FlushDns()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "ipconfig";
                psi.Arguments = "/flushdns";
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                psi.UseShellExecute = false;
                Process p = Process.Start(psi);
                p.WaitForExit();
            }
            catch
            {
                // 刷新失败不影响 hosts 写入结果
            }
        }

        private void RelaunchElevated()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex)
            {
                Log("提升权限失败：" + ex.Message);
            }
        }

        private void OpenUrl(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log("打开失败：" + ex.Message);
            }
        }
    }
}
