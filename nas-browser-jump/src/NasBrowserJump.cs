using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace FileEfficiencySuite
{
    internal static class NasBrowserPath
    {
        public const string Server = "nas-example";
        public const string DefaultSite = "https://nas.example.com/";
        public const string QuickConnectEntry = "https://quickconnect.cn/nas-example";

        public static string Convert(string input)
        {
            if (String.IsNullOrWhiteSpace(input)) throw new ArgumentException("请粘贴共享文件夹地址。");
            string value = null;
            foreach (string line in WebUtility.HtmlDecode(input).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = line.Trim().Trim('"', '\'', '“', '”', '（', '）', '(', ')');
                candidate = Regex.Replace(candidate, @"^(?:📁\s*)?(?:文件夹地址|文件地址|地址|路径|目录)\s*[：:]\s*", "", RegexOptions.IgnoreCase).Trim();
                if (candidate.StartsWith("\\") || candidate.StartsWith("/") || Regex.IsMatch(candidate, @"^[A-Za-z]:[\\/]"))
                {
                    value = candidate;
                    break;
                }
            }
            if (value == null) throw new ArgumentException("没有识别到文件夹地址。请粘贴 \\\\nas-example\\共享文件夹\\...。 ");
            value = value.Replace('\\', '/');
            if (Regex.IsMatch(value, @"^[A-Za-z]:/"))
                throw new ArgumentException("盘符地址无法确定 NAS 共享文件夹。请使用 \\\\nas-example\\共享文件夹\\...。 ");
            if (value.StartsWith("//", StringComparison.Ordinal))
            {
                int slash = value.IndexOf('/', 2);
                if (slash < 0 || !String.Equals(value.Substring(2, slash - 2), Server, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("此 UNC 地址不属于 \\\\nas-example 服务器。");
                value = value.Substring(slash);
            }
            else if (value.StartsWith("/Volumes/", StringComparison.OrdinalIgnoreCase)) value = value.Substring(8);
            else if (value.StartsWith("/volume1/", StringComparison.OrdinalIgnoreCase) || value.StartsWith("/volume2/", StringComparison.OrdinalIgnoreCase)) value = value.Substring(8);

            string[] segments = value.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0) throw new ArgumentException("地址中没有共享文件夹名称。");
            foreach (string segment in segments)
                if (segment == "." || segment == ".." || segment.IndexOfAny(new[] { '?', '#', '\0' }) >= 0)
                    throw new ArgumentException("地址包含无效的路径片段。");
            return "/" + String.Join("/", segments);
        }

        public static Uri Site(string input)
        {
            Uri uri;
            if (!Uri.TryCreate(input.Trim(), UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                uri.AbsolutePath != "/" || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new ArgumentException("DSM 地址应为 HTTPS 根网址，例如 https://nas.example.com:5001/。");
            return uri;
        }

        public static bool IsQuickConnectEntry(string input)
        {
            Uri uri;
            return Uri.TryCreate(input.Trim(), UriKind.Absolute, out uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                (String.Equals(uri.Host, "quickconnect.cn", StringComparison.OrdinalIgnoreCase) &&
                 String.Equals(uri.AbsolutePath.Trim('/'), Server, StringComparison.OrdinalIgnoreCase) ||
                 String.Equals(uri.Host, Server + ".quickconnect.cn", StringComparison.OrdinalIgnoreCase) &&
                 uri.AbsolutePath == "/");
        }

        public static string JumpUrl(Uri site, string path)
        {
            string folder = path.EndsWith("/", StringComparison.Ordinal) ? path : path + "/";
            string launchParam = "openfile=" + Uri.EscapeDataString(folder);
            return site.AbsoluteUri + "?launchApp=SYNO.SDS.App.FileStation3.Instance&launchParam=" + Uri.EscapeDataString(launchParam);
        }

        public static void SelfTest()
        {
            string expected = "/共享文件夹/项目/资料";
            if (Convert(@"\\nas-example\共享文件夹\项目\资料") != expected) throw new Exception("UNC 转换失败");
            if (Convert(@"\共享文件夹\项目\资料") != expected) throw new Exception("网页路径转换失败");
            if (Convert("/共享文件夹/项目/资料") != expected) throw new Exception("斜杠路径转换失败");
            if (Convert("/volume1/共享文件夹/项目/资料") != expected) throw new Exception("volume 路径转换失败");
            string url = JumpUrl(Site(DefaultSite), expected);
            if (!url.Contains("launchParam=openfile%3D%252F%25E5%2585%25B1") || !url.EndsWith("%252F", StringComparison.Ordinal))
                throw new Exception("File Station 跳转网址编码失败");
            try { Convert(@"\\other\share\folder"); throw new Exception("跨服务器路径没有被拒绝"); }
            catch (ArgumentException) { }
            try { Convert(@"C:\folder"); throw new Exception("盘符路径没有被拒绝"); }
            catch (ArgumentException) { }
            if (!IsQuickConnectEntry(QuickConnectEntry)) throw new Exception("QuickConnect 入口识别失败");
        }
    }

    internal sealed class PasteTextBox : TextBox
    {
        public event EventHandler Pasted;
        protected override void WndProc(ref Message m)
        {
            bool pasted = m.Msg == 0x0302;
            base.WndProc(ref m);
            if (pasted && Pasted != null) BeginInvoke(new MethodInvoker(() => Pasted(this, EventArgs.Empty)));
        }
    }

    internal sealed class NasBrowserJumpForm : Form
    {
        private readonly PasteTextBox pathBox = new PasteTextBox();
        private readonly TextBox siteBox = new TextBox();
        private readonly Label status = new Label();
        private readonly Button jumpButton = new Button();
        private readonly WebView2 browser = new WebView2();
        private readonly bool smokeMode;
        private readonly string profileDir = String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("NAS_BROWSER_JUMP_PROFILE"))
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "网页文件夹直达", "BrowserProfile")
            : Environment.GetEnvironmentVariable("NAS_BROWSER_JUMP_PROFILE");
        private string pendingPath;
        private bool loginWasShown;
        private bool browserReady;
        private bool quickConnectAttempted;
        private bool resolvingQuickConnect;

        public NasBrowserJumpForm(string initialPath, bool smokeMode)
        {
            this.smokeMode = smokeMode;
            Text = "网页文件夹直达";
            MinimumSize = new Size(800, 600);
            Size = new Size(1200, 800);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 10F);

            var bar = new Panel { Dock = DockStyle.Top, Height = 116, BackColor = Color.FromArgb(245, 248, 252) };
            Controls.Add(browser);
            Controls.Add(bar);
            browser.Dock = DockStyle.Fill;

            var pathLabel = new Label { Text = "文件夹地址", AutoSize = true, Left = 16, Top = 19 };
            var siteLabel = new Label { Text = "DSM 网页", AutoSize = true, Left = 16, Top = 55 };
            pathBox.SetBounds(110, 12, 900, 28);
            pathBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            pathBox.Text = initialPath ?? "";
            siteBox.SetBounds(110, 48, 900, 28);
            siteBox.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            siteBox.Text = NasBrowserPath.DefaultSite;
            jumpButton.Text = "打开文件夹";
            jumpButton.SetBounds(1020, 12, 145, 30);
            jumpButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            status.SetBounds(110, 85, 1050, 24);
            status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            status.ForeColor = Color.FromArgb(70, 80, 96);
            status.Text = "粘贴 \\\\nas-example\\共享文件夹\\目录，即可在下方网页打开。首次使用请在网页中登录。";
            bar.Controls.Add(pathLabel);
            bar.Controls.Add(pathBox);
            bar.Controls.Add(siteLabel);
            bar.Controls.Add(siteBox);
            bar.Controls.Add(jumpButton);
            bar.Controls.Add(status);
            bar.Resize += (s, e) =>
            {
                pathBox.Width = Math.Max(200, bar.ClientSize.Width - 285);
                siteBox.Width = Math.Max(200, bar.ClientSize.Width - 130);
                jumpButton.Left = bar.ClientSize.Width - 162;
                status.Width = Math.Max(200, bar.ClientSize.Width - 130);
            };

            jumpButton.Click += (s, e) => Jump(true);
            pathBox.Pasted += (s, e) => Jump(false);
            pathBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Jump(true); } };
            Shown += async (s, e) => await InitializeBrowserAsync();
        }

        private async Task InitializeBrowserAsync()
        {
            try
            {
                Directory.CreateDirectory(profileDir);
                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(null, profileDir, null);
                await browser.EnsureCoreWebView2Async(environment);
                browser.CoreWebView2.Settings.IsPasswordAutosaveEnabled = false;
                browser.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                if (smokeMode) { Environment.ExitCode = 0; Close(); return; }
                browser.CoreWebView2.SourceChanged += OnSourceChanged;
                browser.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
                browserReady = true;
                if (!String.IsNullOrWhiteSpace(pathBox.Text)) Jump(false);
                else browser.CoreWebView2.Navigate(NasBrowserPath.Site(siteBox.Text).AbsoluteUri);
            }
            catch (Exception ex)
            {
                if (smokeMode) { Close(); return; }
                SetStatus("内置浏览器启动失败：" + ex.Message, true);
                MessageBox.Show(this, "无法启动内置浏览器。请安装 Microsoft Edge WebView2 Runtime 后重试。\r\n\r\n" + ex.Message,
                    "网页文件夹直达", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Jump(bool alert)
        {
            try
            {
                string path = NasBrowserPath.Convert(pathBox.Text);
                pendingPath = path;
                loginWasShown = false;
                quickConnectAttempted = false;
                resolvingQuickConnect = false;
                SetStatus("目标：" + path + "　正在打开 File Station…", false);
                if (NasBrowserPath.IsQuickConnectEntry(siteBox.Text))
                {
                    if (browserReady) BeginQuickConnect();
                }
                else
                {
                    Uri site = NasBrowserPath.Site(siteBox.Text);
                    if (browserReady) browser.CoreWebView2.Navigate(NasBrowserPath.JumpUrl(site, path));
                }
            }
            catch (Exception ex)
            {
                SetStatus(ex.Message, true);
                if (alert) MessageBox.Show(this, ex.Message, "地址无法跳转", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSourceChanged(object sender, CoreWebView2SourceChangedEventArgs e)
        {
            if (String.IsNullOrEmpty(pendingPath)) return;
            string source = browser.CoreWebView2.Source;
            bool signIn = source.IndexOf("/signin", StringComparison.OrdinalIgnoreCase) >= 0;
            if (resolvingQuickConnect)
            {
                Uri current;
                if (!Uri.TryCreate(source, UriKind.Absolute, out current) || current.Scheme != Uri.UriSchemeHttps ||
                    String.Equals(current.Host, "quickconnect.cn", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(current.Host, NasBrowserPath.Server + ".quickconnect.cn", StringComparison.OrdinalIgnoreCase)) return;
                siteBox.Text = current.GetLeftPart(UriPartial.Authority) + "/";
                resolvingQuickConnect = false;
                if (!signIn)
                {
                    string path = pendingPath;
                    BeginInvoke(new MethodInvoker(() => browser.CoreWebView2.Navigate(
                        NasBrowserPath.JumpUrl(NasBrowserPath.Site(siteBox.Text), path))));
                    return;
                }
            }
            if (signIn)
            {
                loginWasShown = true;
                SetStatus("请在下方网页登录 DSM；登录后将自动打开 " + pendingPath, false);
            }
            else if (loginWasShown)
            {
                loginWasShown = false;
                string path = pendingPath;
                BeginInvoke(new MethodInvoker(() =>
                {
                    try
                    {
                        browser.CoreWebView2.Navigate(NasBrowserPath.JumpUrl(NasBrowserPath.Site(siteBox.Text), path));
                        SetStatus("已登录，正在打开 " + path, false);
                    }
                    catch (Exception ex) { SetStatus(ex.Message, true); }
                }));
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess || String.IsNullOrEmpty(pendingPath)) return;
            if (!quickConnectAttempted && !resolvingQuickConnect)
            {
                BeginQuickConnect();
                return;
            }
            SetStatus("网页连接失败（" + e.WebErrorStatus + "）。请检查网络和 DSM 入口地址。", true);
        }

        private void BeginQuickConnect()
        {
            quickConnectAttempted = true;
            resolvingQuickConnect = true;
            SetStatus("直连未完成，正在通过 QuickConnect 寻找可用入口…", false);
            browser.CoreWebView2.Navigate(NasBrowserPath.QuickConnectEntry);
        }

        private void SetStatus(string value, bool error)
        {
            status.Text = value;
            status.ForeColor = error ? Color.Firebrick : Color.FromArgb(70, 80, 96);
        }
    }
}
