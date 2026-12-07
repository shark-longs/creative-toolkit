using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickRenameApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool startup = args.Any(delegate(string arg) {
                return string.Equals(arg, "--startup", StringComparison.OrdinalIgnoreCase);
            });

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\QuickRename_9A3073F2", out createdNew))
            {
                if (!createdNew)
                {
                    if (!startup)
                    {
                        MessageBox.Show(
                            "快捷重命名已经在后台运行。\r\n\r\n请在资源管理器中选择文件，然后按 Ctrl + Alt + R。",
                            "快捷重命名",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (QuickRenameContext context = new QuickRenameContext(startup))
                {
                    Application.Run(context);
                }
            }
        }
    }

    internal static class AppSettings
    {
        private const string SettingsKeyPath = @"Software\QuickRename";

        public static string ReadString(string name, string fallback)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath))
                {
                    object value = key == null ? null : key.GetValue(name);
                    return value == null ? fallback : Convert.ToString(value);
                }
            }
            catch { return fallback; }
        }

        public static bool ReadBool(string name, bool fallback)
        {
            string value = ReadString(name, fallback ? "1" : "0");
            return value == "1" || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }

        public static int ReadInt(string name, int fallback)
        {
            int value;
            return int.TryParse(ReadString(name, fallback.ToString()), out value) ? value : fallback;
        }

        public static List<string> ReadTypes()
        {
            string defaults = "主图\n副图\n线稿";
            return NormalizeTypes(ReadString("TypeOptions", defaults));
        }

        public static List<string> ReadElementOrder()
        {
            string[] expected = new string[] { "date", "type", "task", "sequence" };
            string saved = ReadString("ElementOrder", string.Join(",", expected));
            List<string> order = saved.Split(',')
                .Select(delegate(string item) { return item.Trim().ToLowerInvariant(); })
                .Where(delegate(string item) { return item.Length > 0; })
                .ToList();
            if (order.Count != expected.Length || order.Distinct().Count() != expected.Length ||
                expected.Any(delegate(string item) { return !order.Contains(item); }))
                return expected.ToList();
            return order;
        }

        public static void SaveElementOrder(List<string> order)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null) return;
                key.SetValue("ElementOrder", string.Join(",", order.ToArray()), RegistryValueKind.String);
            }
        }

        public static List<string> NormalizeTypes(string text)
        {
            return (text ?? "")
                .Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string item) { return item.Trim(); })
                .Where(delegate(string item) { return item.Length > 0; })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public static void SaveRenameSettings(string type, string task, bool includeDate)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
                {
                    if (key == null) return;
                    key.SetValue("LastType", type, RegistryValueKind.String);
                    key.SetValue("LastTask", task, RegistryValueKind.String);
                    key.SetValue("IncludeDate", includeDate ? "1" : "0", RegistryValueKind.String);
                }
            }
            catch { }
        }

        public static void SaveAdvancedSettings(HotKeyConfig hotKey, List<string> types)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法保存参数设置。");
                key.SetValue("HotKeyModifiers", (int)hotKey.Modifiers, RegistryValueKind.DWord);
                key.SetValue("HotKeyKey", (int)hotKey.Key, RegistryValueKind.DWord);
                key.SetValue("TypeOptions", string.Join("\n", types.ToArray()), RegistryValueKind.String);
            }
        }

        public static void SaveHotKey(HotKeyConfig hotKey)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法保存快捷键设置。");
                key.SetValue("HotKeyModifiers", (int)hotKey.Modifiers, RegistryValueKind.DWord);
                key.SetValue("HotKeyKey", (int)hotKey.Key, RegistryValueKind.DWord);
            }
        }

        public static List<FieldDefinition> ReadFieldDefinitions()
        {
            string saved = ReadString("FieldDefinitionsV2", "");
            if (string.IsNullOrWhiteSpace(saved)) return CreateDefaultFields();
            List<FieldDefinition> fields = new List<FieldDefinition>();
            foreach (string line in saved.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string[] values = line.Trim().Split('|');
                    if (values.Length != 8) continue;
                    FieldDefinition field = new FieldDefinition();
                    field.Key = Decode(values[0]);
                    field.Label = Decode(values[1]);
                    field.Kind = (FieldKind)Enum.Parse(typeof(FieldKind), values[2], true);
                    field.DefaultEnabled = values[3] == "1";
                    field.DefaultValue = Decode(values[4]);
                    field.Options = Decode(values[5]).Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    field.Separator = Decode(values[6]);
                    field.IsBuiltIn = values[7] == "1";
                    if (!string.IsNullOrWhiteSpace(field.Key) && !string.IsNullOrWhiteSpace(field.Label)) fields.Add(field);
                }
                catch { }
            }
            if (fields.Count == 0) return CreateDefaultFields();
            FieldDefinition sequence = fields.FirstOrDefault(delegate(FieldDefinition field) { return field.Key == "sequence"; });
            if (sequence != null && sequence.DefaultValue == "01") sequence.DefaultValue = "1";
            if (!ReadBool("SpaceSeparatorDefaultsV1", false))
                foreach (FieldDefinition field in fields) field.Separator = " ";
            return fields;
        }

        public static void SaveFieldDefinitions(List<FieldDefinition> fields)
        {
            List<string> lines = new List<string>();
            foreach (FieldDefinition field in fields)
            {
                lines.Add(string.Join("|", new string[] {
                    Encode(field.Key), Encode(field.Label), field.Kind.ToString(), field.DefaultEnabled ? "1" : "0",
                    Encode(field.DefaultValue), Encode(string.Join("\n", field.Options.ToArray())),
                    Encode(field.Separator), field.IsBuiltIn ? "1" : "0"
                }));
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法保存字段设置。");
                key.SetValue("FieldDefinitionsV2", string.Join("\n", lines.ToArray()), RegistryValueKind.String);
                key.SetValue("SpaceSeparatorDefaultsV1", "1", RegistryValueKind.String);
            }
        }

        public static List<string> ReadFlexibleOrder(List<FieldDefinition> fields)
        {
            List<string> available = fields.Select(delegate(FieldDefinition field) { return field.Key; }).ToList();
            string saved = ReadString("FlexibleElementOrder", "");
            List<string> order = saved.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string item) { return item.Trim(); })
                .Where(delegate(string item) { return available.Contains(item); })
                .Distinct().ToList();
            foreach (string key in available) if (!order.Contains(key)) order.Add(key);
            return order;
        }

        public static void SaveFlexibleOrder(List<string> order)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key != null) key.SetValue("FlexibleElementOrder", string.Join(",", order.ToArray()), RegistryValueKind.String);
            }
        }

        private static List<FieldDefinition> CreateDefaultFields()
        {
            List<string> typeOptions = ReadTypes();
            string defaultType = ReadString("LastType", typeOptions.Count > 0 ? typeOptions[0] : "主图");
            if (!typeOptions.Contains(defaultType)) defaultType = typeOptions.Count > 0 ? typeOptions[0] : "主图";
            return new List<FieldDefinition> {
                new FieldDefinition("date", "时间", FieldKind.Date, true, "", new string[0], " ", true),
                new FieldDefinition("type", "类型", FieldKind.Choice, true, defaultType, typeOptions, " ", true),
                new FieldDefinition("task", "任务名称", FieldKind.Text, true, ReadString("LastTask", ""), new string[0], " ", true),
                new FieldDefinition("sequence", "序号", FieldKind.Sequence, true, "1", new string[0], " ", true),
                new FieldDefinition("ratio", "比例", FieldKind.Choice, false, "9：16", new string[] { "9：16", "1：1", "16：9", "4：3", "3：4" }, " ", true),
                new FieldDefinition("version", "更改次数", FieldKind.Choice, false, "V1", new string[] { "V1", "V2", "V3", "V4", "V5" }, " ", true)
            };
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value ?? ""));
        }

        private static string Decode(string value)
        {
            return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }

        public static void SaveHistory(List<RenameRecord> records)
        {
            if (records == null || records.Count == 0) return;
            List<string> lines = new List<string>();
            foreach (RenameRecord record in records)
            {
                string source = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(record.Source));
                string target = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(record.Target));
                lines.Add(source + "|" + target);
            }
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath))
            {
                if (key == null) throw new InvalidOperationException("无法保存撤回记录。");
                key.SetValue("LastRename", string.Join("\n", lines.ToArray()), RegistryValueKind.String);
            }
        }

        public static List<RenameRecord> ReadHistory()
        {
            List<RenameRecord> records = new List<RenameRecord>();
            string saved = ReadString("LastRename", "");
            foreach (string line in saved.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    string[] fields = line.Trim().Split('|');
                    if (fields.Length != 2) continue;
                    string source = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(fields[0]));
                    string target = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(fields[1]));
                    if (!Path.IsPathRooted(source) || !Path.IsPathRooted(target)) continue;
                    if (!string.Equals(Path.GetDirectoryName(source), Path.GetDirectoryName(target), StringComparison.OrdinalIgnoreCase)) continue;
                    records.Add(new RenameRecord(source, target));
                }
                catch { }
            }
            return records;
        }

        public static void ClearHistory()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, true))
            {
                if (key != null) key.DeleteValue("LastRename", false);
            }
        }
    }

    internal enum FieldKind { Date, Choice, Text, Sequence }

    internal sealed class FieldDefinition
    {
        public string Key;
        public string Label;
        public FieldKind Kind;
        public bool DefaultEnabled;
        public string DefaultValue;
        public List<string> Options;
        public string Separator;
        public bool IsBuiltIn;

        public FieldDefinition() { Options = new List<string>(); Separator = " "; }

        public FieldDefinition(string key, string label, FieldKind kind, bool enabled, string defaultValue,
            IEnumerable<string> options, string separator, bool builtIn)
        {
            Key = key; Label = label; Kind = kind; DefaultEnabled = enabled; DefaultValue = defaultValue;
            Options = options.ToList(); Separator = separator; IsBuiltIn = builtIn;
        }

        public FieldDefinition Clone()
        {
            return new FieldDefinition(Key, Label, Kind, DefaultEnabled, DefaultValue, Options, Separator, IsBuiltIn);
        }

        public override string ToString() { return Label; }
    }

    internal sealed class RenameRecord
    {
        public readonly string Source;
        public readonly string Target;

        public RenameRecord(string source, string target)
        {
            Source = source;
            Target = target;
        }
    }

    internal sealed class HotKeyConfig
    {
        public readonly Keys Modifiers;
        public readonly Keys Key;

        public HotKeyConfig(Keys modifiers, Keys key)
        {
            Modifiers = modifiers & Keys.Modifiers;
            Key = key & Keys.KeyCode;
        }

        public static HotKeyConfig Load()
        {
            Keys modifiers = (Keys)AppSettings.ReadInt("HotKeyModifiers", (int)(Keys.Control | Keys.Alt));
            Keys key = (Keys)AppSettings.ReadInt("HotKeyKey", (int)Keys.R);
            HotKeyConfig config = new HotKeyConfig(modifiers, key);
            return config.IsValid ? config : new HotKeyConfig(Keys.Control | Keys.Alt, Keys.R);
        }

        public bool IsValid
        {
            get
            {
                return Modifiers != Keys.None && Key != Keys.None &&
                    Key != Keys.ControlKey && Key != Keys.ShiftKey && Key != Keys.Menu &&
                    Key != Keys.LWin && Key != Keys.RWin;
            }
        }

        public string DisplayText
        {
            get
            {
                List<string> parts = new List<string>();
                if ((Modifiers & Keys.Control) == Keys.Control) parts.Add("Ctrl");
                if ((Modifiers & Keys.Alt) == Keys.Alt) parts.Add("Alt");
                if ((Modifiers & Keys.Shift) == Keys.Shift) parts.Add("Shift");
                string keyText = Key.ToString();
                if (keyText.Length == 2 && keyText[0] == 'D' && char.IsDigit(keyText[1]))
                    keyText = keyText.Substring(1);
                parts.Add(keyText);
                return string.Join(" + ", parts.ToArray());
            }
        }

        public bool SameAs(HotKeyConfig other)
        {
            return other != null && other.Modifiers == Modifiers && other.Key == Key;
        }
    }

    internal sealed class QuickRenameContext : ApplicationContext, IDisposable
    {
        private const string AppName = "快捷重命名";
        private const string RunValueName = "QuickRename";

        private readonly NotifyIcon trayIcon;
        private readonly HotKeyWindow hotKeyWindow;
        private readonly FlexibleRenameForm renameForm;
        private readonly ExplorerSelection selection;
        private readonly ToolStripMenuItem startupItem;
        private readonly ToolStripMenuItem openItem;
        private readonly ToolStripMenuItem undoItem;
        private bool disposed;

        public QuickRenameContext(bool startup, bool embedded = false)
        {
            HotKeyConfig hotKey = HotKeyConfig.Load();
            selection = new ExplorerSelection();
            renameForm = new FlexibleRenameForm(ShowBalloon, AppSettings.ReadFieldDefinitions(), UndoLastRename, UpdateUndoAvailability);
            hotKeyWindow = new HotKeyWindow(hotKey);
            hotKeyWindow.HotKeyPressed += delegate { ShowRenameWindow(); };

            ContextMenuStrip menu = new ContextMenuStrip();
            openItem = new ToolStripMenuItem();
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += delegate { ShowRenameWindow(); };
            menu.Items.Add(openItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("参数设置…");
            settingsItem.Click += ShowSettings;
            menu.Items.Add(settingsItem);

            undoItem = new ToolStripMenuItem("撤回上次重命名");
            undoItem.Click += delegate { UndoLastRename(); };
            menu.Items.Add(undoItem);

            startupItem = new ToolStripMenuItem("开机自动启动");
            startupItem.CheckOnClick = true;
            startupItem.Checked = IsStartupEnabled();
            startupItem.Click += ToggleStartup;
            menu.Items.Add(startupItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("退出");
            exitItem.Click += delegate { ExitThread(); };
            menu.Items.Add(exitItem);

            trayIcon = new NotifyIcon();
            trayIcon.Icon = SystemIcons.Application;
            trayIcon.Text = "快捷重命名 - Ctrl + Alt + R";
            trayIcon.ContextMenuStrip = menu;
            trayIcon.Visible = !embedded;
            trayIcon.DoubleClick += delegate { ShowRenameWindow(); };
            UpdateHotKeyLabels();
            UpdateUndoAvailability();

            if (!startup && !embedded)
            {
                if (hotKeyWindow.IsRegistered)
                {
                    ShowBalloon("已在后台运行。选择文件后按 " + hotKeyWindow.CurrentConfig.DisplayText + "。", ToolTipIcon.Info);
                }
                else
                {
                    ShowBalloon("快捷键 " + hotKeyWindow.CurrentConfig.DisplayText + " 已被占用，请双击托盘图标使用。", ToolTipIcon.Warning);
                }
            }
        }

        private void ShowSettings(object sender, EventArgs e)
        {
            using (FlexibleSettingsForm dialog = new FlexibleSettingsForm(
                hotKeyWindow.CurrentConfig, renameForm.GetFields()))
            {
                if (dialog.ShowDialog() != DialogResult.OK) return;

                HotKeyConfig previousHotKey = hotKeyWindow.CurrentConfig;
                if (!hotKeyWindow.TryChange(dialog.SelectedHotKey))
                {
                    MessageBox.Show(
                        "快捷键 “" + dialog.SelectedHotKey.DisplayText + "” 已被其他程序占用，原快捷键保持不变。",
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                try
                {
                    AppSettings.SaveHotKey(dialog.SelectedHotKey);
                    AppSettings.SaveFieldDefinitions(dialog.SelectedFields);
                    renameForm.ApplyFields(dialog.SelectedFields);
                    UpdateHotKeyLabels();
                    ShowBalloon("参数已保存，新快捷键为 " + dialog.SelectedHotKey.DisplayText + "。", ToolTipIcon.Info);
                }
                catch (Exception ex)
                {
                    hotKeyWindow.TryChange(previousHotKey);
                    UpdateHotKeyLabels();
                    MessageBox.Show("无法保存参数：" + ex.Message, AppName,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        public void OpenSettingsDialog() { ShowSettings(this, EventArgs.Empty); }
        public void OpenRenameWindow() { ShowRenameWindow(); }
        public void UndoLastRenameCommand() { UndoLastRename(); }
        public bool CanUndo { get { return AppSettings.ReadHistory().Count > 0; } }
        public string HotKeyText { get { return hotKeyWindow.CurrentConfig.DisplayText; } }

        private void UpdateHotKeyLabels()
        {
            string display = hotKeyWindow.CurrentConfig.DisplayText;
            openItem.Text = "快速重命名    " + display;
            trayIcon.Text = "快捷重命名 - " + display;
        }

        private void UpdateUndoAvailability()
        {
            bool available = AppSettings.ReadHistory().Count > 0;
            if (undoItem != null) undoItem.Enabled = available;
            renameForm.SetUndoEnabled(available);
        }

        private void UndoLastRename()
        {
            List<RenameRecord> records = AppSettings.ReadHistory();
            if (records.Count == 0)
            {
                ShowBalloon("没有可以撤回的重命名记录。", ToolTipIcon.Info);
                UpdateUndoAvailability();
                return;
            }

            foreach (RenameRecord record in records)
            {
                if (!File.Exists(record.Target))
                {
                    MessageBox.Show("无法撤回，重命名后的文件不存在：\r\n" + record.Target,
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (File.Exists(record.Source))
                {
                    MessageBox.Show("无法撤回，原文件名已被占用：\r\n" + record.Source,
                        AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            if (records.Select(delegate(RenameRecord item) { return item.Source; }).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Count ||
                records.Select(delegate(RenameRecord item) { return item.Target; }).Distinct(StringComparer.OrdinalIgnoreCase).Count() != records.Count)
            {
                MessageBox.Show("撤回记录包含重复路径，为避免文件冲突已停止操作。",
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            List<RenameRecord> completed = new List<RenameRecord>();
            try
            {
                for (int index = records.Count - 1; index >= 0; index--)
                {
                    RenameRecord record = records[index];
                    File.Move(record.Target, record.Source);
                    completed.Add(record);
                }
                AppSettings.ClearHistory();
                UpdateUndoAvailability();
                ShowBalloon("已撤回上次重命名，共还原 " + records.Count + " 个文件。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                bool rollbackFailed = false;
                for (int index = completed.Count - 1; index >= 0; index--)
                {
                    try
                    {
                        RenameRecord record = completed[index];
                        if (File.Exists(record.Source) && !File.Exists(record.Target))
                            File.Move(record.Source, record.Target);
                    }
                    catch { rollbackFailed = true; }
                }
                MessageBox.Show(
                    rollbackFailed ? "撤回失败且无法完全恢复现场：" + ex.Message : "撤回失败，文件已恢复到撤回前状态：" + ex.Message,
                    AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ShowRenameWindow()
        {
            List<string> selected = selection.GetSelectedFiles();
            renameForm.ShowForFiles(selected);
        }

        private void ShowBalloon(string message, ToolTipIcon icon)
        {
            trayIcon.BalloonTipTitle = AppName;
            trayIcon.BalloonTipText = message;
            trayIcon.BalloonTipIcon = icon;
            trayIcon.ShowBalloonTip(2500);
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    return key != null && key.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        private void ToggleStartup(object sender, EventArgs e)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) throw new InvalidOperationException("无法打开系统启动项设置。");
                    if (startupItem.Checked)
                    {
                        string executable = Application.ExecutablePath;
                        key.SetValue(RunValueName, "\"" + executable + "\" --startup", RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
            }
            catch (Exception ex)
            {
                startupItem.Checked = !startupItem.Checked;
                MessageBox.Show("无法更改开机启动设置：" + ex.Message, AppName,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        protected override void ExitThreadCore()
        {
            renameForm.CloseForExit();
            base.ExitThreadCore();
        }

        public new void Dispose()
        {
            if (disposed) return;
            disposed = true;
            trayIcon.Visible = false;
            trayIcon.Dispose();
            hotKeyWindow.Dispose();
            renameForm.Dispose();
            base.Dispose();
        }
    }

    internal sealed class HotKeyWindow : NativeWindow, IDisposable
    {
        private const int WmHotKey = 0x0312;
        private const uint ModAlt = 0x0001;
        private const uint ModControl = 0x0002;
        private const uint ModNoRepeat = 0x4000;
        private const int HotKeyId = 0x5172;
        private bool registered;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        public event EventHandler HotKeyPressed;

        public bool IsRegistered { get { return registered; } }

        public HotKeyConfig CurrentConfig { get; private set; }

        public HotKeyWindow(HotKeyConfig config)
        {
            CreateHandle(new CreateParams());
            CurrentConfig = config;
            registered = Register(config);
        }

        public bool TryChange(HotKeyConfig next)
        {
            if (next == null || !next.IsValid) return false;
            if (registered && CurrentConfig.SameAs(next)) return true;

            HotKeyConfig previous = CurrentConfig;
            bool wasRegistered = registered;
            if (registered) UnregisterHotKey(Handle, HotKeyId);
            registered = Register(next);
            if (registered)
            {
                CurrentConfig = next;
                return true;
            }

            CurrentConfig = previous;
            registered = wasRegistered && Register(previous);
            return false;
        }

        private bool Register(HotKeyConfig config)
        {
            uint modifiers = ModNoRepeat;
            if ((config.Modifiers & Keys.Control) == Keys.Control) modifiers |= ModControl;
            if ((config.Modifiers & Keys.Alt) == Keys.Alt) modifiers |= ModAlt;
            if ((config.Modifiers & Keys.Shift) == Keys.Shift) modifiers |= 0x0004;
            return RegisterHotKey(Handle, HotKeyId, modifiers, (uint)config.Key);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmHotKey && message.WParam.ToInt32() == HotKeyId)
            {
                EventHandler handler = HotKeyPressed;
                if (handler != null) handler(this, EventArgs.Empty);
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            if (registered) UnregisterHotKey(Handle, HotKeyId);
            registered = false;
            DestroyHandle();
        }
    }

    internal sealed class FlexibleSettingsForm : Form
    {
        private readonly List<FieldDefinition> fields;
        private readonly ListBox fieldList;
        private readonly TextBox hotKeyText;
        private readonly TextBox nameText;
        private readonly CheckBox enabledCheck;
        private readonly TextBox defaultText;
        private readonly TextBox optionsText;
        private readonly TextBox separatorText;
        private readonly Label kindLabel;
        private readonly Label statusLabel;
        private readonly Button deleteButton;
        private FieldDefinition currentField;
        private bool loading;

        public HotKeyConfig SelectedHotKey { get; private set; }
        public List<FieldDefinition> SelectedFields { get; private set; }

        public FlexibleSettingsForm(HotKeyConfig hotKey, List<FieldDefinition> currentFields)
        {
            SelectedHotKey = hotKey;
            fields = currentFields.Select(delegate(FieldDefinition item) { return item.Clone(); }).ToList();
            SelectedFields = fields;
            Text = "参数设置";
            ClientSize = new Size(720, 555);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Color.FromArgb(247, 248, 250);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label title = LabelAt("参数设置", 24, 18, 240, 36);
            title.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
            Controls.Add(title);
            Controls.Add(LabelAt("全局快捷键", 25, 70, 110, 25));
            hotKeyText = new TextBox();
            hotKeyText.Location = new Point(145, 68); hotKeyText.Size = new Size(235, 30);
            hotKeyText.ReadOnly = true; hotKeyText.BackColor = Color.White; hotKeyText.Text = hotKey.DisplayText;
            hotKeyText.KeyDown += CaptureHotKey;
            Controls.Add(hotKeyText);
            Label keyHint = LabelAt("点击输入框后直接按新的组合键", 393, 72, 280, 24);
            keyHint.ForeColor = Color.FromArgb(102, 108, 120); Controls.Add(keyHint);

            Controls.Add(LabelAt("文件信息字段", 25, 118, 150, 25));
            fieldList = new ListBox();
            fieldList.Location = new Point(24, 145); fieldList.Size = new Size(178, 330);
            foreach (FieldDefinition field in fields) fieldList.Items.Add(field);
            fieldList.SelectedIndexChanged += FieldSelectionChanged;
            Controls.Add(fieldList);

            Button addButton = new Button();
            addButton.Text = "+ 添加"; addButton.Location = new Point(24, 485); addButton.Size = new Size(84, 32);
            addButton.Click += AddField; Controls.Add(addButton);
            deleteButton = new Button();
            deleteButton.Text = "删除"; deleteButton.Location = new Point(118, 485); deleteButton.Size = new Size(84, 32);
            deleteButton.Click += DeleteField; Controls.Add(deleteButton);

            GroupBox editor = new GroupBox();
            editor.Text = "字段参数"; editor.Location = new Point(220, 128); editor.Size = new Size(475, 389);
            Controls.Add(editor);
            editor.Controls.Add(LabelAt("名称", 18, 35, 92, 25));
            nameText = new TextBox(); nameText.Location = new Point(122, 32); nameText.Size = new Size(325, 30);
            editor.Controls.Add(nameText);
            enabledCheck = new CheckBox(); enabledCheck.Text = "默认启用";
            enabledCheck.Location = new Point(122, 73); enabledCheck.Size = new Size(130, 26);
            editor.Controls.Add(enabledCheck);
            kindLabel = LabelAt("", 270, 74, 177, 25); kindLabel.ForeColor = Color.FromArgb(102, 108, 120);
            editor.Controls.Add(kindLabel);
            editor.Controls.Add(LabelAt("默认内容", 18, 116, 92, 25));
            defaultText = new TextBox(); defaultText.Location = new Point(122, 113); defaultText.Size = new Size(325, 30);
            editor.Controls.Add(defaultText);
            editor.Controls.Add(LabelAt("候选选项", 18, 159, 92, 25));
            optionsText = new TextBox(); optionsText.Location = new Point(122, 156); optionsText.Size = new Size(325, 138);
            optionsText.Multiline = true; optionsText.ScrollBars = ScrollBars.Vertical;
            editor.Controls.Add(optionsText);
            Label optionHint = LabelAt("选择列表每行一个选项；文本、时间和序号无需填写。", 122, 300, 325, 35);
            optionHint.ForeColor = Color.FromArgb(102, 108, 120); editor.Controls.Add(optionHint);
            editor.Controls.Add(LabelAt("前分隔符", 18, 346, 92, 25));
            separatorText = new TextBox(); separatorText.Location = new Point(122, 343); separatorText.Size = new Size(150, 30);
            separatorText.MaxLength = 8; editor.Controls.Add(separatorText);
            Label separatorHint = LabelAt("“空格”=空格；留空=直接连接", 282, 346, 178, 34);
            separatorHint.ForeColor = Color.FromArgb(102, 108, 120); editor.Controls.Add(separatorHint);

            statusLabel = LabelAt("", 230, 522, 285, 28); statusLabel.ForeColor = Color.FromArgb(190, 62, 62);
            Controls.Add(statusLabel);
            Button cancel = new Button(); cancel.Text = "取消"; cancel.Location = new Point(520, 520); cancel.Size = new Size(82, 32);
            cancel.DialogResult = DialogResult.Cancel; Controls.Add(cancel);
            Button save = new Button(); save.Text = "保存"; save.Location = new Point(612, 520); save.Size = new Size(82, 32);
            save.BackColor = Color.FromArgb(40, 101, 214); save.ForeColor = Color.White; save.FlatStyle = FlatStyle.Flat;
            save.FlatAppearance.BorderSize = 0; save.Click += ValidateAndSave; Controls.Add(save);
            AcceptButton = save; CancelButton = cancel;
            if (fieldList.Items.Count > 0) fieldList.SelectedIndex = 0;
        }

        private void CaptureHotKey(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true; e.Handled = true;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu) return;
            HotKeyConfig candidate = new HotKeyConfig(e.Modifiers, e.KeyCode);
            if (!candidate.IsValid) { statusLabel.Text = "快捷键至少要包含 Ctrl、Alt 或 Shift。"; return; }
            SelectedHotKey = candidate; hotKeyText.Text = candidate.DisplayText; statusLabel.Text = "已录入新快捷键。";
        }

        private void FieldSelectionChanged(object sender, EventArgs e)
        {
            if (loading) return;
            SaveCurrentEditor();
            currentField = fieldList.SelectedItem as FieldDefinition;
            LoadCurrentEditor();
        }

        private void LoadCurrentEditor()
        {
            loading = true;
            bool has = currentField != null;
            nameText.Enabled = has && !currentField.IsBuiltIn;
            enabledCheck.Enabled = has; defaultText.Enabled = has;
            optionsText.Enabled = has && currentField.Kind == FieldKind.Choice;
            separatorText.Enabled = has;
            deleteButton.Enabled = has && !currentField.IsBuiltIn;
            if (has)
            {
                nameText.Text = currentField.Label;
                enabledCheck.Checked = currentField.DefaultEnabled;
                defaultText.Text = currentField.DefaultValue;
                optionsText.Text = string.Join(Environment.NewLine, currentField.Options.ToArray());
                separatorText.Text = currentField.Separator == " " ? "空格" : (currentField.Separator ?? "");
                kindLabel.Text = currentField.Kind == FieldKind.Choice ? "下拉选择" : currentField.Kind == FieldKind.Date ? "日期" : currentField.Kind == FieldKind.Sequence ? "数字序号" : "文本";
            }
            loading = false;
        }

        private void SaveCurrentEditor()
        {
            if (loading || currentField == null) return;
            if (!currentField.IsBuiltIn) currentField.Label = nameText.Text.Trim();
            currentField.DefaultEnabled = enabledCheck.Checked;
            currentField.DefaultValue = defaultText.Text.Trim();
            if (currentField.Kind == FieldKind.Choice)
                currentField.Options = AppSettings.NormalizeTypes(optionsText.Text);
            currentField.Separator = separatorText.Text == "空格" ? " " : separatorText.Text;
            fieldList.Refresh();
        }

        private void AddField(object sender, EventArgs e)
        {
            SaveCurrentEditor();
            FieldDefinition field = new FieldDefinition("custom_" + Guid.NewGuid().ToString("N"), "新字段",
                FieldKind.Choice, true, "选项1", new string[] { "选项1" }, " ", false);
            fields.Add(field); fieldList.Items.Add(field); fieldList.SelectedItem = field;
            nameText.Focus(); nameText.SelectAll();
        }

        private void DeleteField(object sender, EventArgs e)
        {
            FieldDefinition field = fieldList.SelectedItem as FieldDefinition;
            if (field == null || field.IsBuiltIn) return;
            int index = fieldList.SelectedIndex;
            loading = true;
            fields.Remove(field); fieldList.Items.Remove(field); fieldList.SelectedIndex = -1;
            loading = false; currentField = null;
            if (fieldList.Items.Count > 0) fieldList.SelectedIndex = Math.Min(index, fieldList.Items.Count - 1);
        }

        private void ValidateAndSave(object sender, EventArgs e)
        {
            SaveCurrentEditor();
            if (!SelectedHotKey.IsValid) { statusLabel.Text = "请设置有效快捷键。"; return; }
            if (fields.Any(delegate(FieldDefinition field) { return string.IsNullOrWhiteSpace(field.Label); }))
            { statusLabel.Text = "字段名称不能为空。"; return; }
            if (fields.Select(delegate(FieldDefinition field) { return field.Label; }).Distinct(StringComparer.OrdinalIgnoreCase).Count() != fields.Count)
            { statusLabel.Text = "字段名称不能重复。"; return; }
            foreach (FieldDefinition field in fields)
            {
                if ((field.Separator ?? "").Length > 8 || InvalidValue(field.Separator))
                { statusLabel.Text = "“" + field.Label + "”的分隔符无效。"; return; }
                if (field.Kind == FieldKind.Choice)
                {
                    if (field.Options.Count == 0) { statusLabel.Text = "“" + field.Label + "”至少需要一个候选选项。"; return; }
                    if (field.Options.Any(delegate(string value) { return InvalidValue(value); }))
                    { statusLabel.Text = "“" + field.Label + "”包含文件名非法字符。"; return; }
                    if (string.IsNullOrWhiteSpace(field.DefaultValue) || !field.Options.Contains(field.DefaultValue)) field.DefaultValue = field.Options[0];
                }
                else if (field.Kind == FieldKind.Sequence && !Regex.IsMatch(field.DefaultValue ?? "", @"^\d+$"))
                { statusLabel.Text = "序号的默认内容只能是数字。"; return; }
                else if (field.Kind == FieldKind.Text && InvalidValue(field.DefaultValue))
                { statusLabel.Text = "“" + field.Label + "”默认内容包含文件名非法字符。"; return; }
            }
            SelectedFields = fields.Select(delegate(FieldDefinition item) { return item.Clone(); }).ToList();
            DialogResult = DialogResult.OK; Close();
        }

        private static bool InvalidValue(string value)
        {
            return !string.IsNullOrEmpty(value) && Regex.IsMatch(value, "[\\\\/:*?\"<>|]");
        }

        private static Label LabelAt(string text, int x, int y, int width, int height)
        {
            Label label = new Label(); label.Text = text; label.Location = new Point(x, y); label.Size = new Size(width, height); return label;
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly TextBox hotKeyText;
        private readonly TextBox typesText;
        private readonly Label statusLabel;

        public HotKeyConfig SelectedHotKey { get; private set; }
        public List<string> SelectedTypes { get; private set; }

        public SettingsForm(HotKeyConfig currentHotKey, List<string> currentTypes)
        {
            SelectedHotKey = currentHotKey;
            SelectedTypes = currentTypes;

            Text = "参数设置";
            ClientSize = new Size(500, 405);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(247, 248, 250);
            Font = new Font("Microsoft YaHei UI", 9F);

            Label title = NewLabel("参数设置", 25, 20, 200, 36);
            title.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
            Controls.Add(title);

            Label hotKeyLabel = NewLabel("全局快捷键", 27, 72, 110, 24);
            Controls.Add(hotKeyLabel);

            hotKeyText = new TextBox();
            hotKeyText.Location = new Point(145, 69);
            hotKeyText.Size = new Size(325, 30);
            hotKeyText.ReadOnly = true;
            hotKeyText.BackColor = Color.White;
            hotKeyText.Text = currentHotKey.DisplayText;
            hotKeyText.KeyDown += CaptureHotKey;
            hotKeyText.Enter += delegate { statusLabel.Text = "请直接按下新的组合键，例如 Ctrl + Shift + R。"; };
            Controls.Add(hotKeyText);

            Label hotKeyHint = NewLabel("需要至少包含 Ctrl、Alt 或 Shift 中的一个；不支持 Windows 键。", 145, 104, 325, 38);
            hotKeyHint.ForeColor = Color.FromArgb(102, 108, 120);
            Controls.Add(hotKeyHint);

            Label typesLabel = NewLabel("位置 / 类型", 27, 158, 110, 24);
            Controls.Add(typesLabel);

            typesText = new TextBox();
            typesText.Location = new Point(145, 155);
            typesText.Size = new Size(325, 140);
            typesText.Multiline = true;
            typesText.ScrollBars = ScrollBars.Vertical;
            typesText.AcceptsReturn = true;
            typesText.Text = string.Join(Environment.NewLine, currentTypes.ToArray());
            Controls.Add(typesText);

            Label typesHint = NewLabel("每行填写一个选项，例如：主图、副图、线稿。", 145, 301, 325, 24);
            typesHint.ForeColor = Color.FromArgb(102, 108, 120);
            Controls.Add(typesHint);

            Button resetButton = new Button();
            resetButton.Text = "恢复默认";
            resetButton.Location = new Point(27, 352);
            resetButton.Size = new Size(90, 34);
            resetButton.FlatStyle = FlatStyle.Flat;
            resetButton.BackColor = Color.White;
            resetButton.Click += delegate {
                SelectedHotKey = new HotKeyConfig(Keys.Control | Keys.Alt, Keys.R);
                hotKeyText.Text = SelectedHotKey.DisplayText;
                typesText.Text = "主图" + Environment.NewLine + "副图" + Environment.NewLine + "线稿";
                statusLabel.Text = "已恢复默认值，点击“保存”后生效。";
            };
            Controls.Add(resetButton);

            statusLabel = NewLabel("", 145, 326, 325, 24);
            statusLabel.ForeColor = Color.FromArgb(190, 62, 62);
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            Controls.Add(statusLabel);

            Button cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Location = new Point(370, 352);
            cancelButton.Size = new Size(90, 34);
            cancelButton.DialogResult = DialogResult.Cancel;
            cancelButton.FlatStyle = FlatStyle.Flat;
            cancelButton.BackColor = Color.White;
            Controls.Add(cancelButton);

            Button saveButton = new Button();
            saveButton.Text = "保存";
            saveButton.Location = new Point(268, 352);
            saveButton.Size = new Size(90, 34);
            saveButton.FlatStyle = FlatStyle.Flat;
            saveButton.BackColor = Color.FromArgb(40, 101, 214);
            saveButton.ForeColor = Color.White;
            saveButton.FlatAppearance.BorderSize = 0;
            saveButton.Click += ValidateAndSave;
            Controls.Add(saveButton);

            AcceptButton = saveButton;
            CancelButton = cancelButton;
        }

        private void CaptureHotKey(object sender, KeyEventArgs e)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.Menu)
            {
                statusLabel.Text = "请在按住修饰键的同时，再按一个字母、数字或功能键。";
                return;
            }

            HotKeyConfig candidate = new HotKeyConfig(e.Modifiers, e.KeyCode);
            if (!candidate.IsValid)
            {
                statusLabel.Text = "快捷键无效，需要至少包含 Ctrl、Alt 或 Shift 中的一个。";
                return;
            }

            SelectedHotKey = candidate;
            hotKeyText.Text = candidate.DisplayText;
            statusLabel.Text = "已录入新快捷键，点击“保存”后生效。";
        }

        private void ValidateAndSave(object sender, EventArgs e)
        {
            List<string> types = AppSettings.NormalizeTypes(typesText.Text);
            if (types.Count == 0)
            {
                statusLabel.Text = "请至少填写一个位置 / 类型选项。";
                typesText.Focus();
                return;
            }
            if (types.Any(delegate(string item) { return Regex.IsMatch(item, "[\\\\/:*?\"<>|]") || item.Length > 50; }))
            {
                statusLabel.Text = "类型不能包含文件名非法字符，且每项不能超过 50 个字符。";
                typesText.Focus();
                return;
            }
            if (!SelectedHotKey.IsValid)
            {
                statusLabel.Text = "请录入有效的快捷键。";
                hotKeyText.Focus();
                return;
            }

            SelectedTypes = types;
            DialogResult = DialogResult.OK;
            Close();
        }

        private static Label NewLabel(string text, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, height);
            return label;
        }
    }

    internal sealed class ExplorerSelection
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        public List<string> GetSelectedFiles()
        {
            IntPtr foreground = GetForegroundWindow();
            List<string> result = new List<string>();
            object shellObject = null;
            object windowsObject = null;

            try
            {
                Type shellType = Type.GetTypeFromProgID("Shell.Application");
                if (shellType != null)
                {
                    shellObject = Activator.CreateInstance(shellType);
                    dynamic shell = shellObject;
                    windowsObject = shell.Windows();
                    dynamic windows = windowsObject;
                    List<object> preferred = new List<object>();

                    int count = Convert.ToInt32(windows.Count);
                    for (int index = 0; index < count; index++)
                    {
                        object window = windows.Item(index);
                        try
                        {
                            dynamic dynamicWindow = window;
                            IntPtr handle = new IntPtr(Convert.ToInt64(dynamicWindow.HWND));
                            if (handle == foreground)
                                preferred.Add(window);
                            else
                                ReleaseCom(window);
                        }
                        catch
                        {
                            ReleaseCom(window);
                        }
                    }

                    foreach (object window in preferred)
                    {
                        if (ReadWindowSelection(window, result)) break;
                    }

                    foreach (object window in preferred) ReleaseCom(window);
                }
            }
            catch { }
            finally
            {
                ReleaseCom(windowsObject);
                ReleaseCom(shellObject);
            }

            return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private bool ReadWindowSelection(object windowObject, List<string> result)
        {
            object documentObject = null;
            object itemsObject = null;
            try
            {
                dynamic window = windowObject;
                documentObject = window.Document;
                dynamic document = documentObject;
                itemsObject = document.SelectedItems();
                dynamic items = itemsObject;
                int count = Convert.ToInt32(items.Count);

                for (int index = 0; index < count; index++)
                {
                    object itemObject = null;
                    try
                    {
                        itemObject = items.Item(index);
                        dynamic item = itemObject;
                        string path = Convert.ToString(item.Path);
                        if (File.Exists(path)) result.Add(path);
                    }
                    finally { ReleaseCom(itemObject); }
                }

                if (result.Count > 0)
                {
                    return true;
                }
            }
            catch { }
            finally
            {
                ReleaseCom(itemsObject);
                ReleaseCom(documentObject);
            }
            return false;
        }

        private static void ReleaseCom(object value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.FinalReleaseComObject(value); }
            catch { }
        }
    }

    internal sealed class FlexibleRenameForm : Form
    {
        private sealed class FieldRow
        {
            public FieldDefinition Definition;
            public CheckBox Enabled;
            public Control Editor;
        }

        private List<FieldDefinition> fields;
        private readonly Dictionary<string, FieldRow> rows = new Dictionary<string, FieldRow>();
        private readonly FlowLayoutPanel orderPanel;
        private readonly Panel fieldsPanel;
        private readonly Label selectionLabel;
        private readonly Label previewLabel;
        private readonly Label statusLabel;
        private readonly Button renameButton;
        private readonly Button undoButton;
        private readonly Action<string, ToolTipIcon> showBalloon;
        private readonly Action undoAction;
        private readonly Action historyChanged;
        private List<string> selectedPaths = new List<string>();
        private bool exiting;
        private bool rebuilding;

        public FlexibleRenameForm(Action<string, ToolTipIcon> balloonCallback, List<FieldDefinition> definitions,
            Action undoCallback, Action historyChangedCallback)
        {
            showBalloon = balloonCallback; undoAction = undoCallback; historyChanged = historyChangedCallback;
            Text = "快捷重命名"; ClientSize = new Size(620, 648);
            MinimumSize = Size; MaximumSize = Size; StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            BackColor = Color.FromArgb(247, 248, 250); Font = new Font("Microsoft YaHei UI", 9F);
            KeyPreview = true; AutoScaleMode = AutoScaleMode.Dpi;

            Label title = MakeLabel("快速重命名", 28, 18, 300, 37);
            title.Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold); title.ForeColor = Color.FromArgb(28, 32, 40);
            Controls.Add(title);
            Label hint = MakeLabel("勾选需要的信息；拖动标签即可调整最终文件名顺序。", 30, 59, 550, 22);
            hint.ForeColor = Color.FromArgb(102, 108, 120); Controls.Add(hint);

            Panel selectionBox = new Panel(); selectionBox.Location = new Point(28, 90); selectionBox.Size = new Size(564, 48);
            selectionBox.BackColor = Color.White; Controls.Add(selectionBox);
            selectionLabel = MakeLabel("", 13, 8, 424, 32); selectionLabel.AutoEllipsis = true;
            selectionBox.Controls.Add(selectionLabel);
            Button chooseFiles = NewButton("选择文件…", 444, 7, 110);
            chooseFiles.Click += delegate {
                using (OpenFileDialog dialog = new OpenFileDialog())
                {
                    dialog.Title = "选择需要重命名的文件";
                    dialog.Multiselect = true;
                    dialog.CheckFileExists = true;
                    dialog.Filter = "所有文件 (*.*)|*.*";
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        ShowForFiles(dialog.FileNames.ToList());
                }
            };
            selectionBox.Controls.Add(chooseFiles);

            Controls.Add(MakeLabel("拖动顺序", 30, 160, 105, 25));
            orderPanel = new FlowLayoutPanel(); orderPanel.Location = new Point(140, 148); orderPanel.Size = new Size(452, 57);
            orderPanel.Padding = new Padding(5); orderPanel.BackColor = Color.White; orderPanel.WrapContents = false;
            orderPanel.FlowDirection = FlowDirection.LeftToRight; orderPanel.AutoScroll = true; orderPanel.AllowDrop = true;
            orderPanel.DragEnter += OrderDragEnter; orderPanel.DragOver += OrderDragOver; orderPanel.DragDrop += OrderDragDrop;
            Controls.Add(orderPanel);

            fieldsPanel = new Panel(); fieldsPanel.Location = new Point(28, 218); fieldsPanel.Size = new Size(564, 300);
            fieldsPanel.BackColor = Color.White; fieldsPanel.AutoScroll = true; Controls.Add(fieldsPanel);

            Controls.Add(MakeLabel("预览", 30, 535, 100, 25));
            previewLabel = MakeLabel("", 140, 529, 452, 42); previewLabel.ForeColor = Color.FromArgb(40, 101, 214);
            previewLabel.AutoEllipsis = true; Controls.Add(previewLabel);
            statusLabel = MakeLabel("", 30, 574, 562, 28); statusLabel.ForeColor = Color.FromArgb(190, 62, 62);
            Controls.Add(statusLabel);

            undoButton = NewButton("撤回上次重命名", 30, 602, 132); undoButton.Click += delegate { undoAction(); };
            Controls.Add(undoButton);
            Button cancel = NewButton("取消", 400, 602, 90); cancel.Click += delegate { Hide(); }; Controls.Add(cancel);
            renameButton = NewButton("重命名", 502, 602, 90); renameButton.BackColor = Color.FromArgb(40, 101, 214);
            renameButton.ForeColor = Color.White; renameButton.FlatAppearance.BorderSize = 0; renameButton.Click += RenameSelectedFiles;
            Controls.Add(renameButton); AcceptButton = renameButton; CancelButton = cancel;
            FormClosing += HideInsteadOfClose;
            ApplyFields(definitions);
            SetUndoEnabled(AppSettings.ReadHistory().Count > 0);
        }

        public List<FieldDefinition> GetFields()
        {
            return fields.Select(delegate(FieldDefinition item) { return item.Clone(); }).ToList();
        }

        public void ApplyFields(List<FieldDefinition> definitions)
        {
            rebuilding = true;
            fields = definitions.Select(delegate(FieldDefinition item) { return item.Clone(); }).ToList();
            rows.Clear(); fieldsPanel.Controls.Clear(); orderPanel.Controls.Clear();
            int y = 8;
            foreach (FieldDefinition definition in fields)
            {
                FieldRow row = new FieldRow(); row.Definition = definition;
                row.Enabled = new CheckBox(); row.Enabled.Text = definition.Label; row.Enabled.Checked = definition.DefaultEnabled;
                row.Enabled.Location = new Point(10, y + 5); row.Enabled.Size = new Size(112, 28);
                row.Editor = CreateEditor(definition); row.Editor.Location = new Point(130, y + 3); row.Editor.Size = new Size(400, 30);
                row.Editor.Enabled = row.Enabled.Checked;
                row.Enabled.CheckedChanged += delegate(object sender, EventArgs e) {
                    FieldRow changed = rows.Values.FirstOrDefault(delegate(FieldRow item) { return item.Enabled == sender; });
                    if (changed != null) changed.Editor.Enabled = changed.Enabled.Checked;
                    RefreshChipColors(); UpdatePreview();
                };
                HookEditor(row.Editor);
                fieldsPanel.Controls.Add(row.Enabled); fieldsPanel.Controls.Add(row.Editor); rows[definition.Key] = row; y += 42;
            }
            foreach (string key in AppSettings.ReadFlexibleOrder(fields))
            {
                FieldDefinition definition = fields.First(delegate(FieldDefinition item) { return item.Key == key; });
                orderPanel.Controls.Add(CreateChip(definition));
            }
            ReorderFieldRows();
            rebuilding = false; RefreshChipColors(); UpdatePreview();
        }

        private Control CreateEditor(FieldDefinition definition)
        {
            if (definition.Kind == FieldKind.Date)
            {
                DateTimePicker picker = new DateTimePicker(); picker.Format = DateTimePickerFormat.Custom;
                picker.CustomFormat = "yyyy-MM-dd"; picker.Value = DateTime.Today; return picker;
            }
            if (definition.Kind == FieldKind.Choice)
            {
                ComboBox combo = new ComboBox(); combo.DropDownStyle = ComboBoxStyle.DropDownList;
                combo.Items.AddRange(definition.Options.Cast<object>().ToArray());
                int index = combo.FindStringExact(definition.DefaultValue);
                if (combo.Items.Count > 0) combo.SelectedIndex = index >= 0 ? index : 0;
                return combo;
            }
            TextBox text = new TextBox(); text.Text = definition.DefaultValue ?? "";
            if (definition.Kind == FieldKind.Sequence)
            {
                text.MaxLength = 8;
                text.KeyPress += delegate(object sender, KeyPressEventArgs e) {
                    if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
                };
            }
            return text;
        }

        private void HookEditor(Control editor)
        {
            TextBox text = editor as TextBox; if (text != null) text.TextChanged += delegate { UpdatePreview(); };
            ComboBox combo = editor as ComboBox; if (combo != null) combo.SelectedIndexChanged += delegate { UpdatePreview(); };
            DateTimePicker picker = editor as DateTimePicker; if (picker != null) picker.ValueChanged += delegate { UpdatePreview(); };
        }

        private Label CreateChip(FieldDefinition definition)
        {
            Label chip = new Label(); chip.Text = definition.Label; chip.Tag = definition.Key;
            chip.AutoSize = false; chip.Size = new Size(Math.Max(72, Math.Min(112, 28 + definition.Label.Length * 15)), 29);
            chip.Margin = new Padding(3); chip.TextAlign = ContentAlignment.MiddleCenter; chip.BorderStyle = BorderStyle.FixedSingle;
            chip.Cursor = Cursors.SizeAll;
            chip.MouseDown += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left) ((Label)sender).DoDragDrop(sender, DragDropEffects.Move);
            };
            return chip;
        }

        private void RefreshChipColors()
        {
            foreach (Control control in orderPanel.Controls)
            {
                bool enabled = rows.ContainsKey(Convert.ToString(control.Tag)) && rows[Convert.ToString(control.Tag)].Enabled.Checked;
                control.BackColor = enabled ? Color.FromArgb(230, 238, 255) : Color.FromArgb(235, 235, 235);
                control.ForeColor = enabled ? Color.FromArgb(40, 84, 170) : Color.FromArgb(145, 145, 145);
            }
        }

        private void OrderDragEnter(object sender, DragEventArgs e)
        { e.Effect = e.Data.GetDataPresent(typeof(Label)) ? DragDropEffects.Move : DragDropEffects.None; }

        private void OrderDragOver(object sender, DragEventArgs e)
        {
            Label dragged = e.Data.GetData(typeof(Label)) as Label;
            if (dragged == null || dragged.Parent != orderPanel) { e.Effect = DragDropEffects.None; return; }
            Point point = orderPanel.PointToClient(new Point(e.X, e.Y)); int target = orderPanel.Controls.Count - 1;
            for (int index = 0; index < orderPanel.Controls.Count; index++)
            {
                Control item = orderPanel.Controls[index];
                if (point.X < item.Left + item.Width / 2) { target = index; break; }
            }
            if (orderPanel.Controls.GetChildIndex(dragged) != target)
            { orderPanel.Controls.SetChildIndex(dragged, target); orderPanel.PerformLayout(); ReorderFieldRows(); UpdatePreview(); }
            e.Effect = DragDropEffects.Move;
        }

        private void OrderDragDrop(object sender, DragEventArgs e)
        {
            try { AppSettings.SaveFlexibleOrder(GetOrder()); }
            catch { statusLabel.Text = "顺序已调整，但无法保存到下次启动。"; }
            UpdatePreview();
        }

        private List<string> GetOrder()
        {
            return orderPanel.Controls.Cast<Control>()
                .OrderBy(delegate(Control item) { return orderPanel.Controls.GetChildIndex(item); })
                .Select(delegate(Control item) { return Convert.ToString(item.Tag); }).ToList();
        }

        private void ReorderFieldRows()
        {
            if (rows.Count == 0 || orderPanel.Controls.Count == 0) return;
            fieldsPanel.SuspendLayout();
            int y = 8;
            foreach (string key in GetOrder())
            {
                if (!rows.ContainsKey(key)) continue;
                FieldRow row = rows[key];
                row.Enabled.Location = new Point(10, y + 5);
                row.Editor.Location = new Point(130, y + 3);
                y += 42;
            }
            fieldsPanel.AutoScrollMinSize = new Size(0, y + 4);
            fieldsPanel.ResumeLayout(true);
        }

        private string GetValue(FieldRow row)
        {
            DateTimePicker picker = row.Editor as DateTimePicker;
            if (picker != null) return picker.Value.ToString("yyyy-MM-dd");
            return SafePart(row.Editor.Text);
        }

        private string BuildBaseName(Dictionary<string, string> overrides)
        {
            string result = "";
            foreach (string key in GetOrder())
            {
                if (!rows.ContainsKey(key) || !rows[key].Enabled.Checked) continue;
                FieldRow row = rows[key]; string value = overrides != null && overrides.ContainsKey(key) ? overrides[key] : GetValue(row);
                if (string.IsNullOrWhiteSpace(value)) continue;
                result += result.Length == 0 ? value : row.Definition.Separator + value;
            }
            return result;
        }

        private string ValidateFields()
        {
            if (!rows.Values.Any(delegate(FieldRow row) { return row.Enabled.Checked; })) return "请至少启用一个文件信息字段。";
            foreach (FieldRow row in rows.Values.Where(delegate(FieldRow item) { return item.Enabled.Checked; }))
            {
                string value = GetValue(row);
                if (string.IsNullOrWhiteSpace(value)) return "请填写“" + row.Definition.Label + "”。";
                if (row.Definition.Kind == FieldKind.Sequence && !Regex.IsMatch(value, @"^\d+$")) return "序号只能包含数字。";
            }
            return "";
        }

        private void UpdatePreview()
        {
            if (rebuilding || previewLabel == null) return;
            string error = ValidateFields();
            previewLabel.Text = error.Length > 0 ? error : BuildBaseName(null) + ".[原扩展名]";
            renameButton.Enabled = error.Length == 0 && selectedPaths.Count > 0;
        }

        public void ShowForFiles(List<string> paths)
        {
            selectedPaths = paths ?? new List<string>(); statusLabel.Text = "";
            foreach (FieldRow row in rows.Values)
            { DateTimePicker picker = row.Editor as DateTimePicker; if (picker != null) picker.Value = DateTime.Today; }
            if (selectedPaths.Count == 0)
            { selectionLabel.Text = "当前窗口未选中文件。请聚焦资源管理器后按快捷键，或点击“选择文件”。"; selectionLabel.ForeColor = Color.FromArgb(190, 62, 62); }
            else if (selectedPaths.Count == 1)
            { selectionLabel.Text = "已选择：" + Path.GetFileName(selectedPaths[0]) + "\r\n来源：" + Path.GetDirectoryName(selectedPaths[0]); selectionLabel.ForeColor = Color.FromArgb(67, 73, 84); }
            else
            { selectionLabel.Text = "已选择 " + selectedPaths.Count + " 个文件\r\n来源：" + Path.GetDirectoryName(selectedPaths[0]); selectionLabel.ForeColor = Color.FromArgb(67, 73, 84); }
            UpdatePreview(); Show(); Activate();
            FieldRow firstText = rows.Values.FirstOrDefault(delegate(FieldRow row) { return row.Enabled.Checked && row.Editor is TextBox && row.Definition.Kind == FieldKind.Text; });
            if (firstText != null) firstText.Editor.Focus();
        }

        private void RenameSelectedFiles(object sender, EventArgs e)
        {
            string error = ValidateFields(); if (selectedPaths.Count == 0 || error.Length > 0) { UpdatePreview(); return; }
            FieldRow sequenceRow = rows.Values.FirstOrDefault(delegate(FieldRow row) { return row.Definition.Kind == FieldKind.Sequence && row.Enabled.Checked; });
            int start = 0; int width = 1;
            if (sequenceRow != null) { int.TryParse(GetValue(sequenceRow), out start); width = Math.Max(1, GetValue(sequenceRow).Length); }
            List<RenameRecord> targets = new List<RenameRecord>(); List<RenameRecord> completed = new List<RenameRecord>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                for (int index = 0; index < selectedPaths.Count; index++)
                {
                    Dictionary<string, string> values = null;
                    if (sequenceRow != null)
                    { values = new Dictionary<string, string>(); values[sequenceRow.Definition.Key] = (start + index).ToString(new string('0', width)); }
                    string source = selectedPaths[index]; string fileName = BuildBaseName(values) + Path.GetExtension(source);
                    string directory = Path.GetDirectoryName(source); if (directory == null) throw new IOException("无法确定文件所在目录。");
                    string target = Path.Combine(directory, fileName);
                    if (!names.Add(target)) throw new IOException("生成了重复名称，请检查字段内容或启用序号。");
                    if (File.Exists(target) && !string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) throw new IOException("同名文件已存在：" + fileName);
                    targets.Add(new RenameRecord(source, target));
                }
                foreach (RenameRecord target in targets)
                {
                    if (!string.Equals(target.Source, target.Target, StringComparison.OrdinalIgnoreCase))
                    { File.Move(target.Source, target.Target); completed.Add(target); }
                }
                if (completed.Count > 0) AppSettings.SaveHistory(completed);
                historyChanged(); Hide(); showBalloon("已重命名 " + targets.Count + " 个文件。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                bool rollbackFailed = false;
                for (int index = completed.Count - 1; index >= 0; index--)
                {
                    try { RenameRecord item = completed[index]; if (File.Exists(item.Target) && !File.Exists(item.Source)) File.Move(item.Target, item.Source); }
                    catch { rollbackFailed = true; }
                }
                statusLabel.Text = rollbackFailed ? "部分文件已改名且无法完全还原：" + ex.Message : "重命名失败，已还原：" + ex.Message;
            }
        }

        public void SetUndoEnabled(bool enabled) { undoButton.Enabled = enabled; }
        public void CloseForExit() { exiting = true; Close(); }
        private void HideInsteadOfClose(object sender, FormClosingEventArgs e)
        { if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } }
        private static string SafePart(string value)
        {
            string clean = (value ?? "").Trim(); clean = Regex.Replace(clean, "[\\\\/:*?\"<>|]", "-");
            clean = Regex.Replace(clean, @"\s+", " "); return clean.TrimEnd('.', ' ');
        }
        private static Label MakeLabel(string text, int x, int y, int width, int height)
        { Label label = new Label(); label.Text = text; label.Location = new Point(x, y); label.Size = new Size(width, height); return label; }
        private static Button NewButton(string text, int x, int y, int width)
        {
            Button button = new Button(); button.Text = text; button.Location = new Point(x, y); button.Size = new Size(width, 34);
            button.FlatStyle = FlatStyle.Flat; button.BackColor = Color.White; button.FlatAppearance.BorderColor = Color.FromArgb(210, 214, 222); return button;
        }
    }

    internal sealed class RenameForm : Form
    {
        private readonly CheckBox dateCheck;
        private readonly DateTimePicker datePicker;
        private readonly ComboBox typeCombo;
        private readonly TextBox taskText;
        private readonly TextBox sequenceText;
        private readonly Label selectionLabel;
        private readonly Label previewLabel;
        private readonly Label statusLabel;
        private readonly Button renameButton;
        private readonly Button undoButton;
        private readonly FlowLayoutPanel orderPanel;
        private readonly Action<string, ToolTipIcon> showBalloon;
        private readonly Action undoAction;
        private readonly Action historyChanged;
        private List<string> selectedPaths = new List<string>();
        private bool exiting;

        public RenameForm(Action<string, ToolTipIcon> balloonCallback, List<string> typeOptions,
            Action undoCallback, Action historyChangedCallback)
        {
            showBalloon = balloonCallback;
            undoAction = undoCallback;
            historyChanged = historyChangedCallback;
            Text = "快捷重命名";
            ClientSize = new Size(544, 540);
            MinimumSize = Size;
            MaximumSize = Size;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(247, 248, 250);
            Font = new Font("Microsoft YaHei UI", 9F);
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.Dpi;

            Label title = MakeLabel("快速重命名", 28, 20, 300, 37);
            title.Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(28, 32, 40);
            Controls.Add(title);

            Label hint = MakeLabel("为资源管理器中选中的文件组合固定信息，扩展名保持不变。", 30, 61, 480, 22);
            hint.ForeColor = Color.FromArgb(102, 108, 120);
            Controls.Add(hint);

            Panel selectionPanel = new Panel();
            selectionPanel.Location = new Point(28, 93);
            selectionPanel.Size = new Size(488, 52);
            selectionPanel.BackColor = Color.White;
            Controls.Add(selectionPanel);

            selectionLabel = MakeLabel("", 14, 9, 458, 34);
            selectionLabel.ForeColor = Color.FromArgb(67, 73, 84);
            selectionLabel.AutoEllipsis = true;
            selectionPanel.Controls.Add(selectionLabel);

            Controls.Add(MakeFieldLabel("拖动顺序", 162));
            orderPanel = new FlowLayoutPanel();
            orderPanel.Location = new Point(138, 154);
            orderPanel.Size = new Size(378, 45);
            orderPanel.Padding = new Padding(5);
            orderPanel.BackColor = Color.White;
            orderPanel.WrapContents = false;
            orderPanel.FlowDirection = FlowDirection.LeftToRight;
            orderPanel.AllowDrop = true;
            orderPanel.DragEnter += OrderPanelDragEnter;
            orderPanel.DragOver += OrderPanelDragOver;
            orderPanel.DragDrop += OrderPanelDragDrop;
            foreach (string key in AppSettings.ReadElementOrder())
                orderPanel.Controls.Add(CreateOrderChip(key));
            Controls.Add(orderPanel);

            dateCheck = new CheckBox();
            dateCheck.Text = "时间";
            dateCheck.Location = new Point(30, 218);
            dateCheck.Size = new Size(78, 26);
            dateCheck.Checked = AppSettings.ReadBool("IncludeDate", true);
            dateCheck.CheckedChanged += delegate {
                datePicker.Enabled = dateCheck.Checked;
                UpdatePreview();
            };
            Controls.Add(dateCheck);

            datePicker = new DateTimePicker();
            datePicker.Location = new Point(138, 216);
            datePicker.Size = new Size(378, 30);
            datePicker.Format = DateTimePickerFormat.Custom;
            datePicker.CustomFormat = "yyyy-MM-dd";
            datePicker.Value = DateTime.Today;
            datePicker.Enabled = dateCheck.Checked;
            datePicker.ValueChanged += delegate { UpdatePreview(); };
            Controls.Add(datePicker);

            Controls.Add(MakeFieldLabel("类型", 268));
            typeCombo = new ComboBox();
            typeCombo.Location = new Point(138, 266);
            typeCombo.Size = new Size(378, 30);
            typeCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            typeCombo.Items.AddRange(typeOptions.Cast<object>().ToArray());
            string lastType = AppSettings.ReadString("LastType", typeOptions.Count > 0 ? typeOptions[0] : "主图");
            int lastTypeIndex = typeCombo.FindStringExact(lastType);
            if (typeCombo.Items.Count > 0) typeCombo.SelectedIndex = lastTypeIndex >= 0 ? lastTypeIndex : 0;
            typeCombo.TextChanged += delegate { UpdatePreview(); };
            Controls.Add(typeCombo);

            Controls.Add(MakeFieldLabel("任务名称", 318));
            taskText = new TextBox();
            taskText.Location = new Point(138, 316);
            taskText.Size = new Size(378, 30);
            taskText.Text = AppSettings.ReadString("LastTask", "");
            taskText.TextChanged += delegate { UpdatePreview(); };
            Controls.Add(taskText);

            Controls.Add(MakeFieldLabel("序号", 368));
            sequenceText = new TextBox();
            sequenceText.Location = new Point(138, 366);
            sequenceText.Size = new Size(378, 30);
            sequenceText.Text = "01";
            sequenceText.MaxLength = 8;
            sequenceText.TextChanged += delegate { UpdatePreview(); };
            sequenceText.KeyPress += delegate(object sender, KeyPressEventArgs e) {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
            };
            Controls.Add(sequenceText);

            Controls.Add(MakeFieldLabel("预览", 416));
            previewLabel = MakeLabel("", 138, 414, 378, 38);
            previewLabel.ForeColor = Color.FromArgb(40, 101, 214);
            previewLabel.AutoEllipsis = true;
            Controls.Add(previewLabel);

            statusLabel = MakeLabel("", 30, 457, 486, 28);
            statusLabel.ForeColor = Color.FromArgb(190, 62, 62);
            Controls.Add(statusLabel);

            undoButton = new Button();
            undoButton.Text = "撤回上次重命名";
            undoButton.Location = new Point(30, 489);
            undoButton.Size = new Size(132, 34);
            undoButton.FlatStyle = FlatStyle.Flat;
            undoButton.BackColor = Color.White;
            undoButton.FlatAppearance.BorderColor = Color.FromArgb(210, 214, 222);
            undoButton.Click += delegate { undoAction(); };
            Controls.Add(undoButton);

            Button cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Location = new Point(324, 489);
            cancelButton.Size = new Size(90, 34);
            cancelButton.FlatStyle = FlatStyle.Flat;
            cancelButton.BackColor = Color.White;
            cancelButton.FlatAppearance.BorderColor = Color.FromArgb(210, 214, 222);
            cancelButton.Click += delegate { Hide(); };
            Controls.Add(cancelButton);

            renameButton = new Button();
            renameButton.Text = "重命名";
            renameButton.Location = new Point(426, 489);
            renameButton.Size = new Size(90, 34);
            renameButton.FlatStyle = FlatStyle.Flat;
            renameButton.BackColor = Color.FromArgb(40, 101, 214);
            renameButton.ForeColor = Color.White;
            renameButton.FlatAppearance.BorderSize = 0;
            renameButton.Click += RenameSelectedFiles;
            Controls.Add(renameButton);

            AcceptButton = renameButton;
            CancelButton = cancelButton;
            FormClosing += HideInsteadOfClose;
            SetUndoEnabled(AppSettings.ReadHistory().Count > 0);
            UpdatePreview();
        }

        public void ShowForFiles(List<string> paths)
        {
            selectedPaths = paths ?? new List<string>();
            datePicker.Value = DateTime.Today;
            statusLabel.Text = "";

            if (selectedPaths.Count == 0)
            {
                selectionLabel.Text = "未检测到选中的文件。请返回资源管理器选择文件后再按快捷键。";
                selectionLabel.ForeColor = Color.FromArgb(190, 62, 62);
            }
            else if (selectedPaths.Count == 1)
            {
                selectionLabel.Text = "已选择：" + Path.GetFileName(selectedPaths[0]);
                selectionLabel.ForeColor = Color.FromArgb(67, 73, 84);
            }
            else
            {
                selectionLabel.Text = "已选择 " + selectedPaths.Count + " 个文件，序号将从 " + sequenceText.Text + " 开始递增。";
                selectionLabel.ForeColor = Color.FromArgb(67, 73, 84);
            }

            UpdatePreview();
            StartPosition = FormStartPosition.CenterScreen;
            Show();
            Activate();

            if (string.IsNullOrWhiteSpace(taskText.Text)) taskText.Focus();
            else
            {
                sequenceText.Focus();
                sequenceText.SelectAll();
            }
        }

        public List<string> GetTypeOptions()
        {
            return typeCombo.Items.Cast<object>()
                .Select(delegate(object item) { return Convert.ToString(item); })
                .Where(delegate(string item) { return !string.IsNullOrWhiteSpace(item); })
                .ToList();
        }

        public void ApplyTypeOptions(List<string> types)
        {
            string previous = typeCombo.Text;
            typeCombo.BeginUpdate();
            typeCombo.Items.Clear();
            typeCombo.Items.AddRange(types.Cast<object>().ToArray());
            int previousIndex = typeCombo.FindStringExact(previous);
            if (typeCombo.Items.Count > 0) typeCombo.SelectedIndex = previousIndex >= 0 ? previousIndex : 0;
            typeCombo.EndUpdate();
            UpdatePreview();
        }

        public void SetUndoEnabled(bool enabled)
        {
            undoButton.Enabled = enabled;
        }

        private Label CreateOrderChip(string key)
        {
            Dictionary<string, string> names = new Dictionary<string, string>();
            names["date"] = "时间";
            names["type"] = "类型";
            names["task"] = "任务名称";
            names["sequence"] = "序号";

            Label chip = new Label();
            chip.Text = names.ContainsKey(key) ? names[key] : key;
            chip.Tag = key;
            chip.Size = new Size(key == "task" ? 88 : 76, 28);
            chip.Margin = new Padding(3);
            chip.TextAlign = ContentAlignment.MiddleCenter;
            chip.BackColor = Color.FromArgb(230, 238, 255);
            chip.ForeColor = Color.FromArgb(40, 84, 170);
            chip.BorderStyle = BorderStyle.FixedSingle;
            chip.Cursor = Cursors.SizeAll;
            chip.MouseDown += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left)
                    ((Label)sender).DoDragDrop(sender, DragDropEffects.Move);
            };
            return chip;
        }

        private void OrderPanelDragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data.GetDataPresent(typeof(Label)) ? DragDropEffects.Move : DragDropEffects.None;
        }

        private void OrderPanelDragOver(object sender, DragEventArgs e)
        {
            Label dragged = e.Data.GetData(typeof(Label)) as Label;
            if (dragged == null || dragged.Parent != orderPanel)
            {
                e.Effect = DragDropEffects.None;
                return;
            }

            Point point = orderPanel.PointToClient(new Point(e.X, e.Y));
            int targetIndex = orderPanel.Controls.Count - 1;
            for (int index = 0; index < orderPanel.Controls.Count; index++)
            {
                Control control = orderPanel.Controls[index];
                if (point.X < control.Left + control.Width / 2)
                {
                    targetIndex = index;
                    break;
                }
            }

            int currentIndex = orderPanel.Controls.GetChildIndex(dragged);
            if (currentIndex != targetIndex)
            {
                orderPanel.Controls.SetChildIndex(dragged, targetIndex);
                orderPanel.PerformLayout();
                UpdatePreview();
            }
            e.Effect = DragDropEffects.Move;
        }

        private void OrderPanelDragDrop(object sender, DragEventArgs e)
        {
            try { AppSettings.SaveElementOrder(GetElementOrder()); }
            catch { statusLabel.Text = "顺序已调整，但无法保存到下次启动。"; }
            UpdatePreview();
        }

        private List<string> GetElementOrder()
        {
            return orderPanel.Controls.Cast<Control>()
                .OrderBy(delegate(Control control) { return orderPanel.Controls.GetChildIndex(control); })
                .Select(delegate(Control control) { return Convert.ToString(control.Tag); })
                .ToList();
        }

        private List<string> BuildNameParts(string type, string task, string sequence)
        {
            List<string> parts = new List<string>();
            foreach (string key in GetElementOrder())
            {
                if (key == "date" && dateCheck.Checked) parts.Add(datePicker.Value.ToString("yyyy-MM-dd"));
                else if (key == "type") parts.Add(type);
                else if (key == "task") parts.Add(task);
                else if (key == "sequence") parts.Add(sequence);
            }
            return parts;
        }

        public void CloseForExit()
        {
            exiting = true;
            Close();
        }

        private void HideInsteadOfClose(object sender, FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        }

        private void UpdatePreview()
        {
            if (previewLabel == null || renameButton == null) return;
            string type = SafePart(typeCombo.Text);
            string task = SafePart(taskText.Text);
            string sequence = sequenceText.Text.Trim();
            statusLabel.Text = "";

            if (string.IsNullOrWhiteSpace(type))
            {
                previewLabel.Text = "请填写类型";
                renameButton.Enabled = false;
                return;
            }
            if (string.IsNullOrWhiteSpace(task))
            {
                previewLabel.Text = "请填写任务名称";
                renameButton.Enabled = false;
                return;
            }
            if (!Regex.IsMatch(sequence, @"^\d+$"))
            {
                previewLabel.Text = "序号只能包含数字";
                renameButton.Enabled = false;
                return;
            }

            List<string> parts = BuildNameParts(type, task, sequence);
            previewLabel.Text = string.Join("_", parts.ToArray()) + ".[原扩展名]";
            renameButton.Enabled = selectedPaths.Count > 0;
        }

        private void RenameSelectedFiles(object sender, EventArgs e)
        {
            string type = SafePart(typeCombo.Text);
            string task = SafePart(taskText.Text);
            string sequence = sequenceText.Text.Trim();
            int start;

            if (selectedPaths.Count == 0 || string.IsNullOrWhiteSpace(type) ||
                string.IsNullOrWhiteSpace(task) || !int.TryParse(sequence, out start))
            {
                UpdatePreview();
                return;
            }

            int width = Math.Max(1, sequence.Length);
            List<RenameTarget> targets = new List<RenameTarget>();
            List<RenameTarget> completed = new List<RenameTarget>();
            HashSet<string> targetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                for (int index = 0; index < selectedPaths.Count; index++)
                {
                    string source = selectedPaths[index];
                    string currentSequence = (start + index).ToString(new string('0', width));
                    List<string> parts = BuildNameParts(type, task, currentSequence);
                    string fileName = string.Join("_", parts.ToArray()) + Path.GetExtension(source);
                    string directory = Path.GetDirectoryName(source);
                    if (directory == null) throw new InvalidOperationException("无法确定文件所在目录。");
                    string target = Path.Combine(directory, fileName);

                    if (!targetNames.Add(target))
                        throw new IOException("生成了重复的目标名称，请修改序号。");
                    if (File.Exists(target) && !string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("同名文件已存在：" + fileName);

                    targets.Add(new RenameTarget(source, target));
                }

                foreach (RenameTarget target in targets)
                {
                    if (!string.Equals(target.Source, target.Target, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Move(target.Source, target.Target);
                        completed.Add(target);
                    }
                }

                AppSettings.SaveRenameSettings(type, task, dateCheck.Checked);
                List<RenameRecord> history = completed
                    .Select(delegate(RenameTarget item) { return new RenameRecord(item.Source, item.Target); })
                    .ToList();
                if (history.Count > 0) AppSettings.SaveHistory(history);
                historyChanged();
                Hide();
                showBalloon("已重命名 " + targets.Count + " 个文件。", ToolTipIcon.Info);
            }
            catch (Exception ex)
            {
                bool rollbackFailed = false;
                for (int index = completed.Count - 1; index >= 0; index--)
                {
                    try
                    {
                        RenameTarget target = completed[index];
                        if (File.Exists(target.Target) && !File.Exists(target.Source))
                            File.Move(target.Target, target.Source);
                    }
                    catch { rollbackFailed = true; }
                }

                statusLabel.Text = rollbackFailed
                    ? "部分文件已重命名且无法完全还原：" + ex.Message
                    : "重命名失败，已还原更改：" + ex.Message;
            }
        }

        private static string SafePart(string value)
        {
            string clean = (value ?? "").Trim();
            clean = Regex.Replace(clean, "[\\\\/:*?\"<>|]", "-");
            clean = Regex.Replace(clean, @"\s+", " ");
            return clean.TrimEnd('.', ' ');
        }

        private static Label MakeLabel(string text, int x, int y, int width, int height)
        {
            Label label = new Label();
            label.Text = text;
            label.Location = new Point(x, y);
            label.Size = new Size(width, height);
            return label;
        }

        private static Label MakeFieldLabel(string text, int y)
        {
            Label label = MakeLabel(text, 30, y, 90, 26);
            label.TextAlign = ContentAlignment.MiddleLeft;
            return label;
        }

        private sealed class RenameTarget
        {
            public readonly string Source;
            public readonly string Target;

            public RenameTarget(string source, string target)
            {
                Source = source;
                Target = target;
            }
        }
    }
}
