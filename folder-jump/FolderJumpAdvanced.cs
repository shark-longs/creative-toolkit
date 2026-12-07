using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FolderJump
{
    internal static class AppMode
    {
#if SEARCH_MODE
        public const bool Search = true;
        public const string Title = "错误检索跳转";
        public const string ProductId = "FolderJumpSearch";
#else
        public const bool Search = false;
        public const string Title = "错误则前置跳转";
        public const string ProductId = "FolderJumpPrevious";
#endif
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "FolderJump.Advanced.SingleInstance.72B15190", out created))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!created)
                {
                    using (var notice = new StartupToast(AppMode.Title + " 已在运行", "无需重复启动，程序正在监听剪贴板。"))
                        notice.ShowDialog();
                    return;
                }
                Application.Run(new ClipboardMonitor());
                GC.KeepAlive(mutex);
            }
        }
    }

    internal sealed class AppSettings
    {
        public bool Enabled = true;
        public string[] Servers = new[] { "nas-example", "nas-secondary", "nas-third" };
        public bool ShowNotifications = false;
        public bool StartupConfigured = false;
        public bool StartupEnabled = true;
        public bool StartupPreferenceKnown = false;

        private static string ConfigDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppMode.ProductId); }
        }

        private static string ConfigPath { get { return Path.Combine(ConfigDirectory, "settings.ini"); } }

        public static AppSettings Load()
        {
            var value = new AppSettings();
            try
            {
                if (!File.Exists(ConfigPath)) return value;
                foreach (string raw in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    int equals = raw.IndexOf('=');
                    if (equals < 1) continue;
                    string key = raw.Substring(0, equals).Trim().ToLowerInvariant();
                    string data = raw.Substring(equals + 1).Trim();
                    if (key == "enabled") value.Enabled = data != "0";
                    if (key == "notifications") value.ShowNotifications = data != "0";
                    if (key == "startup_initialized") value.StartupConfigured = data != "0";
                    if (key == "startup_enabled")
                    {
                        value.StartupEnabled = data != "0";
                        value.StartupPreferenceKnown = true;
                    }
                    if (key == "servers")
                    {
                        var servers = data.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                            .Select(CleanServer).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                        if (servers.Length > 0) value.Servers = servers;
                    }
                }
            }
            catch { }
            return value;
        }

        public void Save()
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllLines(ConfigPath, new[]
            {
                "enabled=" + (Enabled ? "1" : "0"),
                "notifications=" + (ShowNotifications ? "1" : "0"),
                "startup_initialized=" + (StartupConfigured ? "1" : "0"),
                "startup_enabled=" + (StartupEnabled ? "1" : "0"),
                "servers=" + string.Join(",", Servers.Select(CleanServer).Where(s => s.Length > 0).ToArray())
            }, new UTF8Encoding(false));
        }

        public static string CleanServer(string input)
        {
            return (input ?? "").Trim().Trim('\\', '/');
        }
    }

    internal sealed class ClipboardMonitor : Form
    {
        private const int WM_CLIPBOARDUPDATE = 0x031D;
        private readonly NotifyIcon tray;
        private readonly ToolStripMenuItem enabledItem;
        private readonly ToolStripMenuItem startupItem;
        private readonly ToolStripMenuItem notificationsItem;
        private readonly System.Windows.Forms.Timer copyKeyTimer;
        private readonly System.Windows.Forms.Timer clipboardDebounceTimer;
        private AppSettings settings;
        private string lastClipboardSignature = "";
        private DateTime lastCopyGesture = DateTime.MinValue;
        private DateTime lastRightClick = DateTime.MinValue;
        private bool copyKeysWereDown;
        private bool rightButtonWasDown;
        private int lookupGeneration;
        private readonly bool embedded;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        [DllImport("user32.dll")]
        private static extern bool IsClipboardFormatAvailable(uint format);

        public ClipboardMonitor(bool embedded = false)
        {
            this.embedded = embedded;
            settings = AppSettings.Load();
            settings.ShowNotifications = false;
            if (!embedded)
            {
                if (!settings.StartupPreferenceKnown) settings.StartupEnabled = true;
                try { StartupManager.SetEnabled(settings.StartupEnabled); } catch { }
                settings.StartupConfigured = true;
                settings.StartupPreferenceKnown = true;
                settings.Save();
            }
            Text = AppMode.Title;
            ShowInTaskbar = false;
            WindowState = FormWindowState.Minimized;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;

            enabledItem = new ToolStripMenuItem("监听剪贴板") { Checked = settings.Enabled, CheckOnClick = true };
            enabledItem.CheckedChanged += delegate { settings.Enabled = enabledItem.Checked; settings.Save(); UpdateTooltip(); };

            startupItem = new ToolStripMenuItem("开机自动启动") { Checked = settings.StartupEnabled && StartupManager.IsEnabled(), CheckOnClick = true };
            startupItem.CheckedChanged += delegate
            {
                bool requested = startupItem.Checked;
                try
                {
                    StartupManager.SetEnabled(requested);
                    settings.StartupEnabled = requested;
                    settings.StartupPreferenceKnown = true;
                    settings.Save();
                }
                catch (Exception ex) { MessageBox.Show("无法修改开机启动：" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                startupItem.Checked = StartupManager.IsEnabled();
            };

            notificationsItem = new ToolStripMenuItem("显示跳转通知") { Checked = false, Visible = false };

            var menu = new ContextMenuStrip();
            menu.Items.Add(enabledItem);
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("服务器设置…", null, delegate { ShowSettings(); });
            menu.Items.Add("错题库…", null, delegate { ShowMistakeLibrary(); });
            menu.Items.Add("立即检查剪贴板", null, delegate { ProcessClipboard(true); });
            menu.Items.Add("使用说明", null, delegate { ShowHelp(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Application.Exit(); });

            tray = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Visible = !embedded,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += delegate { ProcessClipboard(true); };
            UpdateTooltip();

            copyKeyTimer = new System.Windows.Forms.Timer { Interval = 40 };
            copyKeyTimer.Tick += delegate { TrackCopyKeys(); };
            copyKeyTimer.Start();

            clipboardDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
            clipboardDebounceTimer.Tick += delegate
            {
                clipboardDebounceTimer.Stop();
                ProcessClipboard(false);
            };

            // The window stays invisible, so force creation of its native handle.
            // Clipboard notifications are delivered to this handle through WndProc.
            IntPtr unusedHandle = Handle;
            if (!embedded)
                new StartupToast(AppMode.Title + " 已启动", "正在后台监听剪贴板，右击托盘图标可进行设置。").Show();
        }

        public bool MonitoringEnabled
        {
            get { return settings.Enabled; }
            set
            {
                settings.Enabled = value;
                enabledItem.Checked = value;
                settings.Save();
                UpdateTooltip();
            }
        }

        public void CheckClipboardNow() { ProcessClipboard(true); }
        public void OpenSettingsDialog() { ShowSettings(); }
        public void OpenMistakeLibraryDialog() { ShowMistakeLibrary(); }
        public void OpenHelpDialog() { ShowHelp(); }

        public async void OpenAddressText(string text)
        {
            List<string> candidates = PathResolver.ExtractCandidates(text ?? "").ToList();
            if (candidates.Count == 0)
            {
                MessageBox.Show("没有识别到有效的文件或文件夹地址。", AppMode.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Resolution resolved = await PathResolver.ResolveFirstAsync(candidates, settings.Servers);
            if (resolved == null || string.IsNullOrEmpty(resolved.Path))
            {
                MessageBox.Show("地址不存在，或当前无法访问共享盘。", AppMode.Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (AppMode.Search && resolved.IsFallback && resolved.Choices != null)
            {
                using (var dialog = new SearchResultsForm(resolved.Original, resolved.Choices))
                    if (dialog.ShowDialog() == DialogResult.OK && dialog.SelectedChoice != null)
                        OpenPath(dialog.SelectedChoice.Path, dialog.SelectedChoice.IsFile);
                return;
            }
            OpenPath(resolved.Path, resolved.IsFile);
        }

        protected override void SetVisibleCore(bool value)
        {
            base.SetVisibleCore(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            AddClipboardFormatListener(Handle);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            RemoveClipboardFormatListener(Handle);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_CLIPBOARDUPDATE && settings.Enabled && IsRecentCopyGesture() && clipboardDebounceTimer != null)
            {
                clipboardDebounceTimer.Stop();
                clipboardDebounceTimer.Start();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (copyKeyTimer != null) { copyKeyTimer.Stop(); copyKeyTimer.Dispose(); }
                if (clipboardDebounceTimer != null) { clipboardDebounceTimer.Stop(); clipboardDebounceTimer.Dispose(); }
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
            }
            base.Dispose(disposing);
        }

        private void TrackCopyKeys()
        {
            bool ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            bool copyOrCut = (GetAsyncKeyState(0x43) & 0x8000) != 0 || (GetAsyncKeyState(0x58) & 0x8000) != 0;
            bool down = ctrl && copyOrCut;
            if (down && !copyKeysWereDown) lastCopyGesture = DateTime.Now;
            copyKeysWereDown = down;

            bool rightDown = (GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (rightDown && !rightButtonWasDown) lastRightClick = DateTime.Now;
            rightButtonWasDown = rightDown;
        }

        private bool IsRecentCopyGesture()
        {
            TrackCopyKeys();
            return (DateTime.Now - lastCopyGesture).TotalMilliseconds <= 1600 ||
                   (DateTime.Now - lastRightClick).TotalMilliseconds <= 8000;
        }

        private void UpdateTooltip()
        {
            if (tray != null) tray.Text = settings.Enabled ? AppMode.Title + "（监听中）" : AppMode.Title + "（已暂停）";
        }

        private void ProcessClipboard(bool manual)
        {
            List<string> candidates = new List<string>();
            List<string> signatureParts = new List<string>();
            try
            {
                // Do not open the clipboard while screenshot or file-copy
                // producers are publishing bitmap/file-drop formats.
                if (IsClipboardFormatAvailable(2) || IsClipboardFormatAvailable(8) ||
                    IsClipboardFormatAvailable(17) || IsClipboardFormatAvailable(15)) return;
                if (!IsClipboardFormatAvailable(13)) return;

                // Explorer uses a file-drop list when the user copies or cuts an
                // actual file/folder. This app only reacts to textual addresses.
                string text = Clipboard.GetText(TextDataFormat.UnicodeText);
                signatureParts.Add("T:" + text);
                candidates.AddRange(PathResolver.ExtractCandidates(text));
            }
            catch { return; }

            string signature = string.Join("\u001f", signatureParts.ToArray());
            if (!manual && string.Equals(signature, lastClipboardSignature, StringComparison.Ordinal)) return;
            if (!manual) lastClipboardSignature = signature;

            if (candidates.Count == 0)
            {
                if (manual) Notify("没有识别到文件夹地址", ToolTipIcon.Info);
                return;
            }

            int generation = Interlocked.Increment(ref lookupGeneration);
            string[] servers = settings.Servers.ToArray();
            Task.Run(async delegate
            {
                Resolution resolved = await PathResolver.ResolveFirstAsync(candidates, servers).ConfigureAwait(false);
                if (generation != lookupGeneration || IsDisposed) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (resolved == null || string.IsNullOrEmpty(resolved.Path))
                    {
                        if (manual) Notify("地址不存在，或当前无法访问共享盘", ToolTipIcon.Warning);
                        return;
                    }
                    if (AppMode.Search && resolved.IsFallback && resolved.Choices != null)
                    {
                        using (var dialog = new SearchResultsForm(resolved.Original, resolved.Choices))
                        {
                            if (dialog.ShowDialog() == DialogResult.OK && dialog.SelectedChoice != null)
                                OpenPath(dialog.SelectedChoice.Path, dialog.SelectedChoice.IsFile);
                        }
                    }
                    else OpenPath(resolved.Path, resolved.IsFile);
                });
            });
        }

        private void OpenPath(string path, bool isFile)
        {
            try
            {
                string containingFolder = isFile ? Path.GetDirectoryName(path) : path;
                string normalized = PathResolver.NormalizeForComparison(containingFolder);
                if (ExplorerWindows.TryActivate(normalized))
                {
                    return;
                }
                // A file address is a navigation hint only. Open its containing
                // folder instead of launching or selecting the file itself.
                string arguments = "\"" + containingFolder + "\"";
                Process.Start(new ProcessStartInfo("explorer.exe", arguments) { UseShellExecute = true });
                ActivateExplorerSoon(normalized);
            }
            catch (Exception ex)
            {
                Notify("打开失败：" + ex.Message, ToolTipIcon.Error);
            }
        }

        private void ActivateExplorerSoon(string normalizedFolder)
        {
            int attempts = 0;
            var timer = new System.Windows.Forms.Timer { Interval = 300 };
            timer.Tick += delegate
            {
                attempts++;
                if (ExplorerWindows.TryActivate(normalizedFolder) || attempts >= 15)
                {
                    timer.Stop();
                    timer.Dispose();
                }
            };
            timer.Start();
        }

        private void Notify(string message, ToolTipIcon icon)
        {
            // Intentionally silent: successful recognition should only surface Explorer.
        }

        private void ShowSettings()
        {
            using (var dialog = new SettingsForm(settings.Servers))
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;
                settings.Servers = dialog.Servers;
                settings.Save();
                Notify("服务器优先顺序已保存", ToolTipIcon.Info);
            }
        }

        private void ShowMistakeLibrary()
        {
            string clipboardText = "";
            try { if (Clipboard.ContainsText()) clipboardText = Clipboard.GetText(TextDataFormat.UnicodeText); } catch { }
            using (var dialog = new MistakeLibraryForm(clipboardText)) dialog.ShowDialog();
        }

        private void ShowHelp()
        {
            string errorBehavior = AppMode.Search
                ? "地址错误时：在有效父目录附近检索，并显示相似候选。"
                : "地址错误时：自动打开最深的有效父目录。";
            MessageBox.Show(
                "复制文件夹或文件地址，程序会自动打开资源管理器。\r\n\r\n" +
                "支持示例：\r\n" +
                @"\\nas-example\共享文件夹\项目资料" + "\r\n" +
                @"/共享文件夹/项目资料" + "\r\n" +
                @"/volume2/11Qronge牌自建站/文件.xlsx" + "\r\n" +
                @"C:\Users\Public" + "\r\n\r\n" +
                errorBehavior + "\r\n" +
                "无服务器前缀的地址会按设置中的顺序尝试共享盘。\r\n" +
                "右击托盘图标可以暂停监听、设置开机启动或调整服务器。",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    internal sealed class StartupToast : Form
    {
        public StartupToast(string title, string message, int displayMilliseconds = 1600)
        {
            Width = 390;
            Height = 118;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            ControlBox = false;
            BackColor = Color.White;
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 18, area.Bottom - Height - 18);
            Controls.Add(new Label { Left = 18, Top = 16, Width = 350, Height = 25, Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold), Text = title });
            Controls.Add(new Label { Left = 18, Top = 46, Width = 350, Height = 42, Text = message });
            var timer = new System.Windows.Forms.Timer { Interval = Math.Max(1000, displayMilliseconds) };
            timer.Tick += delegate { timer.Stop(); timer.Dispose(); Close(); };
            Shown += delegate { timer.Start(); };
            Click += delegate { timer.Stop(); timer.Dispose(); Close(); };
        }
    }

    internal sealed class MistakeRule
    {
        public string Wrong;
        public string Correct;
        public bool Prefix;
        public override string ToString()
        {
            return (Prefix ? "[前缀] " : "[精确] ") + Wrong + "  →  " + Correct;
        }
    }

    internal static class MistakeLibrary
    {
        private static readonly object Sync = new object();
        private static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FolderJump", "mistakes.tsv"); }
        }

        public static List<MistakeRule> Load()
        {
            lock (Sync)
            {
                var result = new List<MistakeRule>();
                try
                {
                    if (!File.Exists(FilePath)) return result;
                    foreach (string line in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string[] fields = line.Split('\t');
                        if (fields.Length != 3) continue;
                        result.Add(new MistakeRule
                        {
                            Prefix = fields[0] == "P",
                            Wrong = Encoding.UTF8.GetString(Convert.FromBase64String(fields[1])),
                            Correct = Encoding.UTF8.GetString(Convert.FromBase64String(fields[2]))
                        });
                    }
                }
                catch { }
                return result;
            }
        }

        public static void Save(List<MistakeRule> rules)
        {
            lock (Sync)
            {
                string directory = Path.GetDirectoryName(FilePath);
                Directory.CreateDirectory(directory);
                string[] lines = rules.Select(r => (r.Prefix ? "P" : "E") + "\t" +
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Wrong ?? "")) + "\t" +
                    Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Correct ?? ""))).ToArray();
                File.WriteAllLines(FilePath, lines, new UTF8Encoding(false));
            }
        }

        public static string Apply(string input)
        {
            string canonicalInput = Canonical(input);
            foreach (MistakeRule rule in Load())
            {
                string wrong = Canonical(rule.Wrong);
                if (!rule.Prefix && string.Equals(canonicalInput, wrong, StringComparison.OrdinalIgnoreCase)) return rule.Correct;
                if (rule.Prefix && canonicalInput.StartsWith(wrong, StringComparison.OrdinalIgnoreCase))
                {
                    string remainder = canonicalInput.Substring(wrong.Length).TrimStart('\\');
                    return (rule.Correct ?? "").TrimEnd('\\', '/') + (remainder.Length > 0 ? "\\" + remainder : "");
                }
            }
            return input;
        }

        private static string Canonical(string value)
        {
            value = (value ?? "").Trim().Trim('"', '\'', '“', '”').Replace('/', '\\');
            if (value.StartsWith("\\\\")) return @"\\" + Regex.Replace(value.Substring(2), @"\\+", @"\");
            return Regex.Replace(value, @"\\+", @"\");
        }
    }

    internal sealed class MistakeLibraryForm : Form
    {
        private readonly ListBox list;
        private readonly TextBox wrong;
        private readonly TextBox correct;
        private readonly CheckBox prefix;
        private List<MistakeRule> rules;

        public MistakeLibraryForm(string clipboardText)
        {
            Text = "错题库";
            Width = 850;
            Height = 520;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            rules = MistakeLibrary.Load();

            list = new ListBox { Left = 14, Top = 14, Width = 805, Height = 210, HorizontalScrollbar = true };
            wrong = new TextBox { Left = 105, Top = 244, Width = 714, Height = 25, Text = (clipboardText ?? "").Trim() };
            correct = new TextBox { Left = 105, Top = 282, Width = 714, Height = 25 };
            prefix = new CheckBox { Left = 105, Top = 320, Width = 520, Height = 28, Text = "作为前缀规则（同一错误前缀下的后续地址也自动替换）" };
            var add = new Button { Left = 582, Top = 366, Width = 115, Text = "保存规则" };
            var delete = new Button { Left = 704, Top = 366, Width = 115, Text = "删除选中" };
            var close = new Button { Left = 704, Top = 414, Width = 115, Text = "关闭", DialogResult = DialogResult.OK };
            add.Click += delegate
            {
                if (string.IsNullOrWhiteSpace(wrong.Text) || string.IsNullOrWhiteSpace(correct.Text))
                {
                    MessageBox.Show("请同时填写无法识别地址和正确地址。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                rules.Add(new MistakeRule { Wrong = wrong.Text.Trim(), Correct = correct.Text.Trim(), Prefix = prefix.Checked });
                MistakeLibrary.Save(rules);
                RefreshList();
                wrong.Clear(); correct.Clear(); prefix.Checked = false;
            };
            delete.Click += delegate
            {
                MistakeRule selected = list.SelectedItem as MistakeRule;
                if (selected == null) return;
                rules.Remove(selected);
                MistakeLibrary.Save(rules);
                RefreshList();
            };
            Controls.AddRange(new Control[]
            {
                list,
                new Label { Left = 14, Top = 247, Width = 85, Text = "无法识别地址" }, wrong,
                new Label { Left = 14, Top = 285, Width = 85, Text = "正确地址" }, correct,
                prefix, add, delete, close
            });
            AcceptButton = add;
            CancelButton = close;
            RefreshList();
        }

        private void RefreshList()
        {
            list.Items.Clear();
            foreach (MistakeRule rule in rules) list.Items.Add(rule);
        }
    }

    internal sealed class Resolution
    {
        public string Path;
        public bool IsFile;
        public bool IsFallback;
        public string Original;
        public List<SearchChoice> Choices;
    }

    internal sealed class SearchChoice
    {
        public string Path;
        public bool IsFile;
        public double Score;
        public bool IsParent;
        public override string ToString()
        {
            return IsParent ? "[打开最深有效父目录]  " + Path : "[相似度 " + Math.Round(Score * 100) + "%]  " + Path;
        }
    }

    internal static class PathResolver
    {
        private static readonly Regex LabelPrefix = new Regex(@"^[\s\u200B-\u200D\uFEFF\p{So}\p{Sk}\p{Cs}\p{P}]*?(?:文件夹地址|文件地址|文件位置|地址|路径|目录)\s*\d*\s*[：:]\s*", RegexOptions.IgnoreCase);
        private static readonly Regex DrivePath = new Regex(@"[A-Za-z]:[\\/][^\r\n]+", RegexOptions.Compiled);
        private static readonly Regex UncPath = new Regex(@"(?:\\\\|//)[^\\/\s]+[\\/][^\r\n]+", RegexOptions.Compiled);

        public static IEnumerable<string> ExtractCandidates(string input)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(input)) return result;
            string decoded = input.Trim();
            if (decoded.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                try { decoded = new Uri(decoded).LocalPath; } catch { }
            }
            foreach (string rawLine in decoded.Replace('\0', ' ').Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = CleanCandidate(rawLine);
                if (LooksLikePath(line)) result.Add(line);
            }
            return result.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static string CleanCandidate(string text)
        {
            string value = DecodeHtmlEntities(text ?? "");
            value = Regex.Replace(value, @"[\u200B-\u200D\uFEFF]", "").Trim();
            value = LabelPrefix.Replace(value, "").Trim();

            // Strip icons/bullets surrounding a path, without touching symbols
            // inside actual folder or file names.
            value = Regex.Replace(value, @"^[\s\p{So}\p{Sk}\p{Cs}•·►▶→➡]+", "");
            value = Regex.Replace(value, @"[\s\p{So}\p{Sk}\p{Cs}]+$", "").Trim();

            bool unwrapped;
            do
            {
                unwrapped = false;
                if (value.Length >= 2 &&
                    ((value[0] == '"' && value[value.Length - 1] == '"') ||
                     (value[0] == '\'' && value[value.Length - 1] == '\'') ||
                     (value[0] == '“' && value[value.Length - 1] == '”') ||
                     (value[0] == '(' && value[value.Length - 1] == ')') ||
                     (value[0] == '（' && value[value.Length - 1] == '）') ||
                     (value[0] == '[' && value[value.Length - 1] == ']') ||
                     (value[0] == '【' && value[value.Length - 1] == '】')))
                {
                    value = value.Substring(1, value.Length - 2).Trim();
                    unwrapped = true;
                }
            } while (unwrapped);
            return value;
        }

        private static string DecodeHtmlEntities(string value)
        {
            value = Regex.Replace(value, @"&#x([0-9a-fA-F]{1,6});", delegate(Match match)
            {
                try { return char.ConvertFromUtf32(Convert.ToInt32(match.Groups[1].Value, 16)); }
                catch { return match.Value; }
            });
            value = Regex.Replace(value, @"&#([0-9]{1,7});", delegate(Match match)
            {
                try { return char.ConvertFromUtf32(Convert.ToInt32(match.Groups[1].Value, 10)); }
                catch { return match.Value; }
            });
            return value.Replace("&nbsp;", " ").Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&amp;", "&");
        }

        private static bool LooksLikePath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            return value.StartsWith("\\") || value.StartsWith("/") || Regex.IsMatch(value, @"^[A-Za-z]:[\\/]");
        }

        public static async Task<Resolution> ResolveFirstAsync(IEnumerable<string> candidates, string[] servers)
        {
            var allVariants = new List<Tuple<string, string>>();
            foreach (string raw in candidates)
            {
                string learned = MistakeLibrary.Apply(raw);
                foreach (string path in BuildVariants(learned, servers)) allVariants.Add(Tuple.Create(path, raw));
            }

            var fastTasks = new List<Task<Resolution>>();
            foreach (var variant in allVariants)
            {
                fastTasks.Add(ResolveExactVariant(variant.Item1, variant.Item2));
                fastTasks.Add(FindWhitespaceEquivalentPath(variant.Item1, variant.Item2, 2200));
            }
            Resolution fast = await FirstSuccessful(fastTasks, 2500).ConfigureAwait(false);
            if (fast != null) return fast;

            var fallbackTasks = allVariants.Select(variant => FindFallback(variant.Item1, variant.Item2)).ToList();
            Resolution fallback = await FirstSuccessful(fallbackTasks, 4500).ConfigureAwait(false);
            if (fallback != null) return fallback;
            return null;
        }

        private static async Task<Resolution> ResolveExactVariant(string path, string original)
        {
            int kind = await GetPathKindWithTimeout(path, 2200).ConfigureAwait(false);
            return kind > 0 ? new Resolution { Path = TrimEndingSlash(path), IsFile = kind == 2, Original = original } : null;
        }

        private static async Task<Resolution> FirstSuccessful(List<Task<Resolution>> tasks, int timeoutMs)
        {
            var pending = new List<Task<Resolution>>(tasks);
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (pending.Count > 0)
            {
                int remaining = (int)(deadline - DateTime.UtcNow).TotalMilliseconds;
                if (remaining <= 0) break;
                Task delay = Task.Delay(remaining);
                var waitSet = pending.Cast<Task>().Concat(new[] { delay }).ToArray();
                Task completed = await Task.WhenAny(waitSet).ConfigureAwait(false);
                if (completed == delay) break;
                Task<Resolution> resultTask = (Task<Resolution>)completed;
                pending.Remove(resultTask);
                if (!resultTask.IsFaulted && !resultTask.IsCanceled && resultTask.Result != null) return resultTask.Result;
            }
            return null;
        }

        private static IEnumerable<string> BuildVariants(string raw, string[] servers)
        {
            string value = NormalizeSeparators(raw);
            if (Regex.IsMatch(value, @"^[A-Za-z]:\\") || value.StartsWith("\\\\")) return new[] { value };

            string suffix = value.TrimStart('\\');
            if (suffix.Equals("volume1", StringComparison.OrdinalIgnoreCase) || suffix.Equals("volume2", StringComparison.OrdinalIgnoreCase) || suffix.Equals("Volumes", StringComparison.OrdinalIgnoreCase)) return new string[0];
            if (suffix.StartsWith("volume1\\", StringComparison.OrdinalIgnoreCase) || suffix.StartsWith("volume2\\", StringComparison.OrdinalIgnoreCase) || suffix.StartsWith("Volumes\\", StringComparison.OrdinalIgnoreCase)) suffix = suffix.Substring(8);
            string first = suffix.Split('\\')[0];
            string explicitServer = servers.FirstOrDefault(s => string.Equals(AppSettings.CleanServer(s), first, StringComparison.OrdinalIgnoreCase));
            if (explicitServer != null) return new[] { @"\\" + suffix };
            return servers.Select(s => @"\\" + AppSettings.CleanServer(s) + @"\" + suffix).Distinct(StringComparer.OrdinalIgnoreCase);
        }

        private static async Task<int> GetPathKindWithTimeout(string path, int timeoutMs)
        {
            Task<int> check = Task.Run(delegate
            {
                try { if (Directory.Exists(path)) return 1; if (File.Exists(path)) return 2; }
                catch { }
                return 0;
            });
            Task finished = await Task.WhenAny(check, Task.Delay(timeoutMs)).ConfigureAwait(false);
            return finished == check ? check.Result : 0;
        }

        private static async Task<Resolution> FindWhitespaceEquivalentPath(string path, string original, int timeoutMs)
        {
            Task<Resolution> check = Task.Run(delegate
            {
                try
                {
                    string root;
                    string[] parts;
                    SplitRoot(path, out root, out parts);
                    if (root == null || !Directory.Exists(root)) return null;
                    string current = root;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string exact = Path.Combine(current, parts[i]);
                        if (Directory.Exists(exact)) { current = exact; continue; }
                        if (i == parts.Length - 1 && File.Exists(exact)) return new Resolution { Path = exact, IsFile = true, Original = original };
                        string wanted = CollapseWhitespace(parts[i]);
                        IEnumerable<string> entries = i == parts.Length - 1 ? Directory.EnumerateFileSystemEntries(current) : Directory.EnumerateDirectories(current);
                        string match = entries.FirstOrDefault(p => string.Equals(CollapseWhitespace(Path.GetFileName(p)), wanted, StringComparison.OrdinalIgnoreCase));
                        if (match == null) return null;
                        current = match;
                    }
                    return new Resolution { Path = TrimEndingSlash(current), IsFile = File.Exists(current), Original = original };
                }
                catch { return null; }
            });
            Task finished = await Task.WhenAny(check, Task.Delay(timeoutMs)).ConfigureAwait(false);
            return finished == check ? check.Result : null;
        }

        private static async Task<Resolution> FindFallback(string path, string original)
        {
            return await Task.Run(delegate
            {
                try
                {
                    string root;
                    string[] parts;
                    SplitRoot(path, out root, out parts);
                    if (root == null || parts.Length == 0 || !Directory.Exists(root)) return null;
                    string current = root;
                    int matched = 0;
                    while (matched < parts.Length)
                    {
                        string next = Path.Combine(current, parts[matched]);
                        if (!Directory.Exists(next)) break;
                        current = next;
                        matched++;
                    }
                    int remaining = parts.Length - matched;
                    if (remaining < 1 || matched < 1 || remaining > 4) return null;

                    bool strong = remaining == 1 || matched >= 3;
                    if (!strong)
                    {
                        string wanted = parts[matched];
                        strong = Directory.EnumerateDirectories(current).Any(p => Similarity(Path.GetFileName(p), wanted) >= 0.72);
                    }
                    if (!strong) return null;

                    var resolution = new Resolution { Path = current, IsFile = false, IsFallback = true, Original = original };
                    if (AppMode.Search) resolution.Choices = SearchNearby(current, parts.Skip(matched).ToArray());
                    return resolution;
                }
                catch { return null; }
            }).ConfigureAwait(false);
        }

        private static List<SearchChoice> SearchNearby(string ancestor, string[] missingParts)
        {
            var choices = new List<SearchChoice> { new SearchChoice { Path = ancestor, IsFile = false, IsParent = true, Score = 1 } };
            string finalName = missingParts[missingParts.Length - 1];
            string firstMissing = missingParts[0];
            bool likelyFile = LooksLikeFileName(finalName);
            string expectedExtension = likelyFile ? Path.GetExtension(finalName) : "";
            var queue = new Queue<Tuple<string, int>>();
            queue.Enqueue(Tuple.Create(ancestor, 0));
            int visited = 0;
            int maxDepth = Math.Min(4, missingParts.Length + 1);
            DateTime deadline = DateTime.UtcNow.AddSeconds(3);

            while (queue.Count > 0 && visited < 600 && DateTime.UtcNow < deadline)
            {
                var node = queue.Dequeue();
                IEnumerable<string> entries;
                try { entries = Directory.EnumerateFileSystemEntries(node.Item1).Take(800).ToArray(); }
                catch { continue; }
                foreach (string entry in entries)
                {
                    visited++;
                    bool isDir = Directory.Exists(entry);
                    string name = Path.GetFileName(entry);
                    double finalScore = Similarity(name, finalName);
                    double firstScore = node.Item2 == 0 ? Similarity(name, firstMissing) : 0;
                    double score = Math.Max(finalScore, firstScore * 0.92);
                    if (likelyFile && !isDir && string.Equals(Path.GetExtension(name), expectedExtension, StringComparison.OrdinalIgnoreCase)) score = Math.Max(score, 0.48);
                    if ((!likelyFile || !isDir) && score >= 0.42)
                        choices.Add(new SearchChoice { Path = entry, IsFile = !isDir, Score = score });
                    if (isDir && node.Item2 < maxDepth) queue.Enqueue(Tuple.Create(entry, node.Item2 + 1));
                    if (visited >= 600 || DateTime.UtcNow >= deadline) break;
                }
            }
            return choices.Take(1).Concat(choices.Skip(1).OrderByDescending(c => c.Score).ThenBy(c => c.Path.Length).Take(20)).ToList();
        }

        private static bool LooksLikeFileName(string name)
        {
            string extension = Path.GetExtension(name ?? "");
            return extension.Length >= 2 && extension.Length <= 12 && !extension.Contains(" ");
        }

        private static double Similarity(string left, string right)
        {
            left = CollapseWhitespace(left).ToLowerInvariant();
            right = CollapseWhitespace(right).ToLowerInvariant();
            if (left == right) return 1;
            if (left.Length == 0 || right.Length == 0) return 0;
            int[,] d = new int[left.Length + 1, right.Length + 1];
            for (int i = 0; i <= left.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= right.Length; j++) d[0, j] = j;
            for (int i = 1; i <= left.Length; i++)
                for (int j = 1; j <= right.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (left[i - 1] == right[j - 1] ? 0 : 1));
            return 1.0 - (double)d[left.Length, right.Length] / Math.Max(left.Length, right.Length);
        }

        private static void SplitRoot(string path, out string root, out string[] parts)
        {
            root = null;
            parts = new string[0];
            if (path.StartsWith("\\\\"))
            {
                string[] all = path.TrimStart('\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (all.Length < 2) return;
                root = @"\\" + all[0] + @"\" + all[1];
                parts = all.Skip(2).ToArray();
                return;
            }
            if (Regex.IsMatch(path, @"^[A-Za-z]:\\"))
            {
                root = Path.GetPathRoot(path);
                parts = path.Substring(root.Length).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            }
        }

        private static string CollapseWhitespace(string value)
        {
            return Regex.Replace((value ?? "").Trim(), @"\s+", " ");
        }

        private static string NormalizeSeparators(string value)
        {
            value = CleanCandidate(value).Replace('/', '\\');
            if (Regex.IsMatch(value, @"^[A-Za-z]:\\")) return value;
            if (value.StartsWith("\\\\")) return @"\\" + Regex.Replace(value.Substring(2), @"\\+", @"\");
            return @"\" + Regex.Replace(value.TrimStart('\\'), @"\\+", @"\");
        }

        private static string TrimEndingSlash(string value)
        {
            if (Regex.IsMatch(value, @"^[A-Za-z]:\\$")) return value;
            return value.TrimEnd('\\');
        }

        public static string NormalizeForComparison(string value)
        {
            try { value = Path.GetFullPath(value); } catch { }
            return TrimEndingSlash(NormalizeSeparators(value)).ToLowerInvariant();
        }
    }

    internal static class ExplorerWindows
    {
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        public static bool TryActivate(string normalizedTarget)
        {
            object shell = null;
            object windows = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType == null) return false;
                shell = Activator.CreateInstance(shellType);
                windows = shellType.InvokeMember("Windows", System.Reflection.BindingFlags.InvokeMethod, null, shell, null);
                int count = (int)windows.GetType().InvokeMember("Count", System.Reflection.BindingFlags.GetProperty, null, windows, null);
                for (int i = 0; i < count; i++)
                {
                    object window = null;
                    try
                    {
                        window = windows.GetType().InvokeMember("Item", System.Reflection.BindingFlags.InvokeMethod, null, windows, new object[] { i });
                        if (window == null) continue;
                        string url = Convert.ToString(window.GetType().InvokeMember("LocationURL", System.Reflection.BindingFlags.GetProperty, null, window, null));
                        if (string.IsNullOrEmpty(url) || !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) continue;
                        string local = new Uri(url).LocalPath;
                        if (PathResolver.NormalizeForComparison(local) == normalizedTarget)
                        {
                            long rawHandle = Convert.ToInt64(window.GetType().InvokeMember("HWND", System.Reflection.BindingFlags.GetProperty, null, window, null));
                            IntPtr hwnd = new IntPtr(rawHandle);
                            ShowWindow(hwnd, 9);
                            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                            SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                            BringWindowToTop(hwnd);
                            SetForegroundWindow(hwnd);
                            return true;
                        }
                    }
                    catch { }
                    finally { if (window != null && Marshal.IsComObject(window)) Marshal.FinalReleaseComObject(window); }
                }
            }
            catch { }
            finally
            {
                if (windows != null && Marshal.IsComObject(windows)) Marshal.FinalReleaseComObject(windows);
                if (shell != null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
            }
            return false;
        }
    }

    internal static class StartupManager
    {
        private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private static string ValueName { get { return AppMode.ProductId; } }

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath, false))
                {
                    string value = key == null ? null : key.GetValue(ValueName) as string;
                    string expected = "\"" + Application.ExecutablePath + "\" --startup";
                    if (!string.Equals(value, expected, StringComparison.OrdinalIgnoreCase)) return false;
                }
                using (RegistryKey approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedKeyPath, false))
                {
                    byte[] state = approvedKey == null ? null : approvedKey.GetValue(ValueName) as byte[];
                    if (state != null && state.Length > 0 && (state[0] == 3 || state[0] == 7)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        public static void SetEnabled(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                if (enabled) key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" --startup");
                else key.DeleteValue(ValueName, false);
                if (enabled)
                {
                    key.DeleteValue(AppMode.Search ? "FolderJumpPrevious" : "FolderJumpSearch", false);
                    key.DeleteValue("FolderJump", false);
                }
            }
            if (enabled)
            {
                using (RegistryKey approvedKey = Registry.CurrentUser.OpenSubKey(StartupApprovedKeyPath, true))
                {
                    if (approvedKey != null) approvedKey.DeleteValue(ValueName, false);
                }
            }
        }
    }

    internal sealed class SearchResultsForm : Form
    {
        private readonly ListBox results;
        public SearchChoice SelectedChoice { get; private set; }

        public SearchResultsForm(string original, List<SearchChoice> choices)
        {
            Text = "错误检索结果";
            Width = 820;
            Height = 430;
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = false;
            TopMost = true;
            ShowInTaskbar = true;
            MinimumSize = new Size(620, 330);

            var label = new Label
            {
                Left = 14,
                Top = 14,
                Width = 775,
                Height = 48,
                Text = "原地址无法直接访问。此窗口不会自动关闭，请选择可能的目标：\r\n" + original,
                AutoEllipsis = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            results = new ListBox
            {
                Left = 14,
                Top = 68,
                Width = 775,
                Height = 270,
                HorizontalScrollbar = true,
                IntegralHeight = false,
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
            };
            foreach (SearchChoice choice in choices) results.Items.Add(choice);
            if (results.Items.Count > 0) results.SelectedIndex = results.Items.Count > 1 ? 1 : 0;

            var open = new Button { Left = 630, Top = 348, Width = 75, Text = "跳转", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            var cancel = new Button { Left = 714, Top = 348, Width = 75, Text = "取消", Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            open.Click += delegate
            {
                SelectedChoice = results.SelectedItem as SearchChoice;
                if (SelectedChoice == null) return;
                DialogResult = DialogResult.OK;
                Close();
            };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            results.DoubleClick += delegate
            {
                SelectedChoice = results.SelectedItem as SearchChoice;
                if (SelectedChoice != null) { DialogResult = DialogResult.OK; Close(); }
            };
            Controls.AddRange(new Control[] { label, results, open, cancel });
            AcceptButton = open;
            CancelButton = cancel;
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly TextBox servers;
        public string[] Servers { get; private set; }

        public SettingsForm(string[] current)
        {
            Text = "共享盘服务器设置";
            Width = 440;
            Height = 250;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            var label = new Label { Left = 16, Top = 16, Width = 390, Height = 42, Text = "每行填写一个服务器名；缺少前缀时按从上到下的顺序查找：" };
            servers = new TextBox { Left = 16, Top = 58, Width = 390, Height = 90, Multiline = true, ScrollBars = ScrollBars.Vertical, Text = string.Join(Environment.NewLine, current) };
            var ok = new Button { Left = 250, Top = 162, Width = 75, Text = "保存", DialogResult = DialogResult.OK };
            var cancel = new Button { Left = 331, Top = 162, Width = 75, Text = "取消", DialogResult = DialogResult.Cancel };
            ok.Click += delegate
            {
                Servers = servers.Lines.Select(AppSettings.CleanServer).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (Servers.Length == 0)
                {
                    MessageBox.Show("请至少填写一个服务器名。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    DialogResult = DialogResult.None;
                }
            };
            Controls.AddRange(new Control[] { label, servers, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
