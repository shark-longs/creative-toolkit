using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

[assembly: AssemblyTitle("帧鉴视频格式检测")]
[assembly: AssemblyDescription("本地检测视频编码与封装格式")]
[assembly: AssemblyCompany("帧鉴")]
[assembly: AssemblyProduct("帧鉴视频格式检测")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ZhenJianVideoInspector
{
    internal sealed class InspectionResult
    {
        public string FileName;
        public string FileSize;
        public string Container;
        public string VideoCodec;
        public string CodecId;
        public string AudioCodec;
        public string Modified;

        public bool IsStandard
        {
            get { return VideoCodec == "H.264 / AVC" && Container == "MP4"; }
        }
    }

    internal static class VideoInspector
    {
        private const int SampleSize = 6 * 1024 * 1024;

        public static InspectionResult Analyze(string path)
        {
            FileInfo file = new FileInfo(path);
            byte[] bytes = ReadSamples(path, file.Length);
            string text = Encoding.ASCII.GetString(bytes);
            string extension = file.Extension.TrimStart('.').ToLowerInvariant();

            string container = DetectContainer(bytes, text, extension);
            string codecId;
            string videoCodec = DetectVideoCodec(text, extension, out codecId);
            string audioCodec = DetectAudioCodec(text, extension);

            return new InspectionResult
            {
                FileName = file.Name,
                FileSize = FormatBytes(file.Length),
                Container = container,
                VideoCodec = videoCodec,
                CodecId = codecId,
                AudioCodec = audioCodec,
                Modified = file.LastWriteTime.ToString("yyyy-MM-dd HH:mm")
            };
        }

        private static byte[] ReadSamples(string path, long length)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (length <= SampleSize * 2)
                {
                    byte[] all = new byte[(int)length];
                    ReadFully(stream, all, 0, all.Length);
                    return all;
                }

                byte[] joined = new byte[SampleSize * 2];
                ReadFully(stream, joined, 0, SampleSize);
                stream.Seek(-SampleSize, SeekOrigin.End);
                ReadFully(stream, joined, SampleSize, SampleSize);
                return joined;
            }
        }

        private static void ReadFully(Stream stream, byte[] buffer, int offset, int count)
        {
            int read;
            while (count > 0 && (read = stream.Read(buffer, offset, count)) > 0)
            {
                offset += read;
                count -= read;
            }
        }

        private static string DetectContainer(byte[] bytes, string text, string extension)
        {
            if (bytes.Length >= 12 && text.Substring(4, 8).Contains("ftyp"))
            {
                if (text.Substring(8, Math.Min(8, text.Length - 8)).Contains("qt  ")) return "MOV / QuickTime";
                return "MP4";
            }
            if (Starts(bytes, 0x1A, 0x45, 0xDF, 0xA3))
                return text.ToLowerInvariant().Contains("webm") ? "WebM" : "MKV / Matroska";
            if (text.StartsWith("RIFF") && text.Length >= 12 && text.Substring(8, 4) == "AVI ") return "AVI";
            if (text.StartsWith("OggS")) return "Ogg";
            if (text.StartsWith("FLV")) return "FLV";
            if (Starts(bytes, 0x00, 0x00, 0x01, 0xBA)) return "MPEG Program Stream";
            if (bytes.Length > 376 && bytes[0] == 0x47 && (bytes[188] == 0x47 || bytes[376] == 0x47)) return "MPEG-TS";

            switch (extension)
            {
                case "mp4": case "m4v": return "MP4";
                case "mov": return "MOV / QuickTime";
                case "mkv": return "MKV / Matroska";
                case "webm": return "WebM";
                case "avi": return "AVI";
                case "ogv": return "Ogg";
                case "ts": case "mts": return "MPEG-TS";
                case "flv": return "FLV";
                default: return "未知封装";
            }
        }

        private static string DetectVideoCodec(string text, string extension, out string codecId)
        {
            if (ContainsAny(text, "avc1", "avc3", "V_MPEG4/ISO/AVC")) { codecId = "avc1"; return "H.264 / AVC"; }
            if (ContainsAny(text, "hvc1", "hev1", "V_MPEGH/ISO/HEVC")) { codecId = "hvc1"; return "H.265 / HEVC"; }
            if (ContainsAny(text, "av01", "V_AV1")) { codecId = "av01"; return "AV1"; }
            if (ContainsAny(text, "vp09", "V_VP9")) { codecId = "vp09"; return "VP9"; }
            if (ContainsAny(text, "vp08", "V_VP8")) { codecId = "vp8"; return "VP8"; }
            if (ContainsAny(text, "mp4v")) { codecId = "mp4v"; return "MPEG-4 Visual"; }
            if (ContainsAny(text, "dvh1", "dvhe")) { codecId = "dvhe"; return "Dolby Vision / HEVC"; }
            if (extension == "ogv") { codecId = "theora"; return "Theora（推测）"; }
            codecId = "unknown";
            return "未识别";
        }

        private static string DetectAudioCodec(string text, string extension)
        {
            if (ContainsAny(text, "Opus", "A_OPUS")) return "Opus";
            if (ContainsAny(text, "mp4a", "A_AAC")) return "AAC";
            if (ContainsAny(text, "ec-3", "dec3")) return "E-AC-3";
            if (ContainsAny(text, "ac-3", "dac3")) return "AC-3";
            if (ContainsAny(text, "fLaC", "A_FLAC")) return "FLAC";
            if (ContainsAny(text, "A_MPEG/L3")) return "MP3";
            if (ContainsAny(text, "lpcm", "sowt", "twos")) return "PCM";
            if (extension == "webm") return "Opus / Vorbis（可能）";
            return "未识别";
        }

        private static bool ContainsAny(string text, params string[] markers)
        {
            foreach (string marker in markers) if (text.Contains(marker)) return true;
            return false;
        }

        private static bool Starts(byte[] bytes, params byte[] values)
        {
            if (bytes.Length < values.Length) return false;
            for (int i = 0; i < values.Length; i++) if (bytes[i] != values[i]) return false;
            return true;
        }

        private static string FormatBytes(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(unit > 1 ? "0.00" : "0.0") + " " + units[unit];
        }
    }

    internal sealed class WarningDialog : Form
    {
        private static readonly Color Ink = Color.FromArgb(23, 25, 22);
        private static readonly Color Paper = Color.FromArgb(250, 249, 244);
        private static readonly Color Orange = Color.FromArgb(189, 91, 0);

        public WarningDialog(InspectionResult result)
        {
            Text = "非标准格式提示";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(500, 350);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Paper;
            Font = CreateUiFont("Microsoft YaHei UI", 9F, FontStyle.Regular);

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(28);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
            Controls.Add(root);

            TableLayoutPanel heading = new TableLayoutPanel();
            heading.Dock = DockStyle.Fill;
            heading.ColumnCount = 2;
            heading.RowCount = 1;
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70F));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.Controls.Add(heading, 0, 0);

            Label icon = MakeDockLabel("!", 20F, FontStyle.Bold, Orange, ContentAlignment.MiddleCenter);
            icon.BackColor = Color.FromArgb(255, 240, 215);
            icon.Margin = new Padding(0, 2, 14, 18);
            heading.Controls.Add(icon, 0, 0);

            TableLayoutPanel headingText = new TableLayoutPanel();
            headingText.Dock = DockStyle.Fill;
            headingText.RowCount = 2;
            headingText.ColumnCount = 1;
            headingText.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            headingText.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            heading.Controls.Add(headingText, 1, 0);
            headingText.Controls.Add(MakeDockLabel("检测到非标准格式", 17F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft), 0, 0);
            headingText.Controls.Add(MakeDockLabel("并非标准编码格式或封装格式。\r\n日常标准组合应为 H.264 编码 + MP4 封装。", 9.5F, FontStyle.Regular, Color.FromArgb(89, 92, 85), ContentAlignment.TopLeft), 0, 1);

            TableLayoutPanel details = new TableLayoutPanel();
            details.Dock = DockStyle.Fill;
            details.BackColor = Color.FromArgb(238, 236, 229);
            details.Padding = new Padding(16, 12, 16, 12);
            details.ColumnCount = 2;
            details.RowCount = 2;
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            details.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            details.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            details.Controls.Add(MakeDockLabel("当前编码", 8F, FontStyle.Regular, Color.FromArgb(102, 105, 97), ContentAlignment.MiddleLeft), 0, 0);
            details.Controls.Add(MakeDockLabel("当前封装", 8F, FontStyle.Regular, Color.FromArgb(102, 105, 97), ContentAlignment.MiddleLeft), 1, 0);
            details.Controls.Add(MakeDockLabel(result.VideoCodec, 11F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft), 0, 1);
            details.Controls.Add(MakeDockLabel(result.Container, 11F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft), 1, 1);
            root.Controls.Add(details, 0, 1);

            Button close = new Button();
            close.Text = "我知道了";
            close.DialogResult = DialogResult.OK;
            close.FlatStyle = FlatStyle.Flat;
            close.FlatAppearance.BorderSize = 0;
            close.BackColor = Ink;
            close.ForeColor = Color.White;
            close.Font = CreateUiFont("Microsoft YaHei UI", 9F, FontStyle.Bold);
            close.Dock = DockStyle.Right;
            close.Width = 120;
            close.Margin = new Padding(0);
            root.Controls.Add(close, 0, 3);
            AcceptButton = close;
        }

        private static Label MakeDockLabel(string text, float size, FontStyle style, Color color, ContentAlignment alignment)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = CreateUiFont("Microsoft YaHei UI", size, style);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.Dock = DockStyle.Fill;
            label.TextAlign = alignment;
            label.AutoEllipsis = true;
            label.Margin = new Padding(0);
            return label;
        }

        private static Font CreateUiFont(string family, float designSize, FontStyle style)
        {
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
            {
                float dpi = Math.Max(96F, graphics.DpiX);
                return new Font(family, designSize * 96F / dpi, style, GraphicsUnit.Point);
            }
        }
    }

    internal sealed class MainForm : Form
    {
        private static readonly Color Background = Color.FromArgb(242, 240, 233);
        private static readonly Color Paper = Color.FromArgb(250, 249, 244);
        private static readonly Color Ink = Color.FromArgb(23, 25, 22);
        private static readonly Color Muted = Color.FromArgb(102, 105, 97);
        private static readonly Color Blue = Color.FromArgb(45, 99, 255);
        private static readonly Color Lime = Color.FromArgb(199, 242, 91);

        private readonly Label fileName;
        private readonly Label fileMeta;
        private readonly Label codecLarge;
        private readonly Label codecId;
        private readonly Label status;
        private readonly Label containerValue;
        private readonly Label videoValue;
        private readonly Label audioValue;
        private readonly Label modifiedValue;
        private readonly Button browseButton;

        public MainForm()
        {
            Text = "帧鉴 · 视频编码格式检测";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(1120, 720);
            MinimumSize = new Size(920, 640);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Background;
            Font = CreateUiFont("Microsoft YaHei UI", 9F, FontStyle.Regular);
            AllowDrop = true;
            Icon = CreateAppIcon();
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 118F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            Controls.Add(root);

            Panel header = new Panel();
            header.Dock = DockStyle.Fill;
            root.Controls.Add(header, 0, 0);

            Panel mark = new Panel();
            mark.BackColor = Ink;
            mark.Padding = new Padding(10);
            mark.SetBounds(28, 12, 42, 44);
            Panel markCore = new Panel();
            markCore.Dock = DockStyle.Fill;
            markCore.BackColor = Lime;
            mark.Controls.Add(markCore);
            header.Controls.Add(mark);

            Label brand = MakeDockLabel("帧鉴 · 视频格式检测", 13F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft);
            brand.Dock = DockStyle.None;
            brand.SetBounds(86, 12, 300, 44);
            header.Controls.Add(brand);
            Label privacy = MakeDockLabel("●  本地解析 · 文件不会上传", 8.5F, FontStyle.Regular, Muted, ContentAlignment.MiddleRight);
            privacy.Dock = DockStyle.None;
            privacy.SetBounds(790, 12, 300, 44);
            privacy.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            header.Controls.Add(privacy);

            TableLayoutPanel intro = new TableLayoutPanel();
            intro.Dock = DockStyle.Fill;
            intro.Padding = new Padding(28, 8, 28, 12);
            intro.ColumnCount = 2;
            intro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64F));
            intro.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            TableLayoutPanel introText = new TableLayoutPanel();
            introText.Dock = DockStyle.Fill;
            introText.RowCount = 2;
            introText.ColumnCount = 1;
            introText.RowStyles.Add(new RowStyle(SizeType.Percent, 66F));
            introText.RowStyles.Add(new RowStyle(SizeType.Percent, 34F));
            introText.Controls.Add(MakeDockLabel("看清视频的编码底细。", 29F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft), 0, 0);
            introText.Controls.Add(MakeDockLabel("标准组合：H.264 编码 + MP4 封装", 10F, FontStyle.Bold, Blue, ContentAlignment.MiddleLeft), 0, 1);
            intro.Controls.Add(introText, 0, 0);
            intro.Controls.Add(MakeDockLabel("拖入视频或点击选择，立即判断是否符合日常标准格式。", 10F, FontStyle.Regular, Muted, ContentAlignment.MiddleRight), 1, 0);
            root.Controls.Add(intro, 0, 1);

            TableLayoutPanel workspaceFrame = new TableLayoutPanel();
            workspaceFrame.Dock = DockStyle.Fill;
            workspaceFrame.Padding = new Padding(28, 0, 28, 12);
            workspaceFrame.ColumnCount = 2;
            workspaceFrame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57F));
            workspaceFrame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43F));
            root.Controls.Add(workspaceFrame, 0, 2);

            TableLayoutPanel left = new TableLayoutPanel();
            left.Dock = DockStyle.Fill;
            left.Padding = new Padding(34, 30, 34, 26);
            left.BackColor = Paper;
            left.ColumnCount = 1;
            left.RowCount = 7;
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 114F));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 40F));
            workspaceFrame.Controls.Add(left, 0, 0);

            Panel glyphHost = new Panel();
            glyphHost.Dock = DockStyle.Fill;
            glyphHost.BackColor = Paper;
            Label uploadGlyph = MakeDockLabel("＋", 24F, FontStyle.Bold, Ink, ContentAlignment.MiddleCenter);
            uploadGlyph.Font = CreateUiFont("Microsoft YaHei UI", 24F, FontStyle.Bold);
            uploadGlyph.AutoEllipsis = false;
            uploadGlyph.BackColor = Lime;
            uploadGlyph.Dock = DockStyle.Left;
            uploadGlyph.Width = 72;
            glyphHost.Controls.Add(uploadGlyph);
            left.Controls.Add(glyphHost, 0, 0);

            fileName = MakeDockLabel("将视频拖到窗口中", 19F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft);
            left.Controls.Add(fileName, 0, 1);
            fileMeta = MakeDockLabel("支持 MP4、MOV、MKV、WebM、AVI、TS 等格式", 8.5F, FontStyle.Regular, Muted, ContentAlignment.TopLeft);
            left.Controls.Add(fileMeta, 0, 2);

            Panel buttonHost = new Panel();
            buttonHost.Dock = DockStyle.Fill;
            buttonHost.BackColor = Paper;
            browseButton = new Button();
            browseButton.Text = "选择视频文件  ↗";
            browseButton.FlatStyle = FlatStyle.Flat;
            browseButton.FlatAppearance.BorderSize = 0;
            browseButton.BackColor = Ink;
            browseButton.ForeColor = Color.White;
            browseButton.Font = CreateUiFont("Microsoft YaHei UI", 9.5F, FontStyle.Bold);
            browseButton.Dock = DockStyle.Left;
            browseButton.Width = 180;
            browseButton.Margin = new Padding(0);
            browseButton.Click += delegate { Browse(); };
            buttonHost.Controls.Add(browseButton);
            left.Controls.Add(buttonHost, 0, 3);

            TableLayoutPanel verdict = new TableLayoutPanel();
            verdict.Dock = DockStyle.Fill;
            verdict.BackColor = Color.FromArgb(237, 235, 227);
            verdict.Padding = new Padding(18, 10, 18, 10);
            verdict.ColumnCount = 2;
            verdict.RowCount = 2;
            verdict.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            verdict.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            verdict.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            verdict.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Label verdictCaption = MakeDockLabel("视频编码", 8F, FontStyle.Regular, Muted, ContentAlignment.MiddleLeft);
            verdict.SetColumnSpan(verdictCaption, 2);
            verdict.Controls.Add(verdictCaption, 0, 0);
            codecLarge = MakeDockLabel("等待检测", 23F, FontStyle.Bold, Ink, ContentAlignment.MiddleLeft);
            verdict.Controls.Add(codecLarge, 0, 1);
            codecId = MakeDockLabel("—", 9F, FontStyle.Bold, Blue, ContentAlignment.MiddleRight);
            verdict.Controls.Add(codecId, 1, 1);
            left.Controls.Add(verdict, 0, 5);
            status = MakeDockLabel("请选择一个视频文件", 9F, FontStyle.Bold, Muted, ContentAlignment.MiddleLeft);
            left.Controls.Add(status, 0, 6);

            TableLayoutPanel right = new TableLayoutPanel();
            right.Dock = DockStyle.Fill;
            right.Padding = new Padding(34, 28, 34, 24);
            right.BackColor = Ink;
            right.ColumnCount = 1;
            right.RowCount = 6;
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            workspaceFrame.Controls.Add(right, 1, 0);

            TableLayoutPanel overview = new TableLayoutPanel();
            overview.Dock = DockStyle.Fill;
            overview.RowCount = 2;
            overview.ColumnCount = 1;
            overview.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            overview.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            overview.Controls.Add(MakeDockLabel("INSPECTION / 01", 7F, FontStyle.Regular, Color.FromArgb(141, 146, 136), ContentAlignment.MiddleLeft), 0, 0);
            overview.Controls.Add(MakeDockLabel("格式概览", 18F, FontStyle.Bold, Color.White, ContentAlignment.TopLeft), 0, 1);
            right.Controls.Add(overview, 0, 0);

            containerValue = AddResultRow(right, "封装格式 / CONTAINER", "等待文件", 1);
            videoValue = AddResultRow(right, "视频编码 / VIDEO", "等待分析", 2);
            audioValue = AddResultRow(right, "音频编码 / AUDIO", "等待分析", 3);
            modifiedValue = AddResultRow(right, "文件修改时间 / MODIFIED", "—", 4);

            root.Controls.Add(MakeDockLabel("隐私优先   视频只在本机读取，不经过服务器。", 8F, FontStyle.Regular, Muted, ContentAlignment.MiddleLeft), 0, 3);
            root.GetControlFromPosition(0, 3).Padding = new Padding(28, 0, 0, 0);
        }

        private Label AddResultRow(TableLayoutPanel parent, string caption, string value, int row)
        {
            TableLayoutPanel item = new TableLayoutPanel();
            item.Dock = DockStyle.Fill;
            item.Margin = new Padding(0, 0, 0, 8);
            item.ColumnCount = 1;
            item.RowCount = 2;
            item.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
            item.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            item.Controls.Add(MakeDockLabel(caption, 7F, FontStyle.Regular, Color.FromArgb(125, 130, 120), ContentAlignment.MiddleLeft), 0, 0);
            Label val = MakeDockLabel(value, 14F, FontStyle.Bold, Color.White, ContentAlignment.MiddleLeft);
            item.Controls.Add(val, 0, 1);
            parent.Controls.Add(item, 0, row);
            return val;
        }

        private static Label MakeDockLabel(string text, float size, FontStyle style, Color color, ContentAlignment alignment)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = CreateUiFont("Microsoft YaHei UI", size, style);
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.Dock = DockStyle.Fill;
            label.TextAlign = alignment;
            label.AutoEllipsis = true;
            label.Margin = new Padding(0);
            return label;
        }

        private static Font CreateUiFont(string family, float designSize, FontStyle style)
        {
            using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
            {
                float dpi = Math.Max(96F, graphics.DpiX);
                return new Font(family, designSize * 96F / dpi, style, GraphicsUnit.Point);
            }
        }

        private void Browse()
        {
            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "选择要检测的视频";
                dialog.Filter = "视频文件|*.mp4;*.mov;*.m4v;*.mkv;*.webm;*.avi;*.ogv;*.ts;*.mts;*.flv;*.mpg;*.mpeg|所有文件|*.*";
                if (dialog.ShowDialog(this) == DialogResult.OK) Inspect(dialog.FileName);
            }
        }

        private void Inspect(string path)
        {
            try
            {
                InspectionResult result = VideoInspector.Analyze(path);
                fileName.Text = result.FileName;
                fileMeta.Text = result.FileSize + "  ·  " + Path.GetExtension(path).ToUpperInvariant();
                codecLarge.Text = result.VideoCodec;
                codecId.Text = result.CodecId;
                containerValue.Text = result.Container;
                videoValue.Text = result.VideoCodec;
                audioValue.Text = result.AudioCodec;
                modifiedValue.Text = result.Modified;
                browseButton.Text = "选择其他视频  ↗";

                if (result.IsStandard)
                {
                    status.Text = "●  标准格式：H.264 + MP4";
                    status.ForeColor = Color.FromArgb(76, 132, 29);
                }
                else
                {
                    status.Text = "●  并非标准编码格式或封装格式";
                    status.ForeColor = Color.FromArgb(189, 91, 0);
                    using (WarningDialog warning = new WarningDialog(result)) warning.ShowDialog(this);
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(this, "无法读取该视频文件。\r\n\r\n" + error.Message, "读取失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        private void OnDragDrop(object sender, DragEventArgs e)
        {
            string[] files = e.Data == null ? null : e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0) Inspect(files[0]);
        }

        private static Icon CreateAppIcon()
        {
            using (Bitmap bitmap = new Bitmap(64, 64))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.Clear(Ink);
                using (Pen pen = new Pen(Lime, 5F))
                {
                    graphics.DrawRectangle(pen, 13, 15, 38, 34);
                    graphics.DrawLine(pen, 21, 22, 21, 42);
                    graphics.DrawLine(pen, 31, 22, 31, 42);
                    graphics.DrawLine(pen, 41, 22, 41, 42);
                }
                IntPtr handle = bitmap.GetHicon();
                try { return (Icon)Icon.FromHandle(handle).Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);
    }

    internal static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--render-preview")
            {
                try
                {
                    SetProcessDPIAware();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using (MainForm form = new MainForm())
                    {
                        form.Show();
                        Application.DoEvents();
                        using (Bitmap preview = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(preview, new Rectangle(Point.Empty, preview.Size));
                            preview.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        form.Hide();
                    }
                    return 0;
                }
                catch (Exception error)
                {
                    File.WriteAllText(args[1] + ".error.txt", error.ToString(), Encoding.UTF8);
                    return 3;
                }
            }

            if (args.Length >= 2 && args[0] == "--self-test")
            {
                try
                {
                    string standardPath = Path.Combine(Path.GetTempPath(), "zhenjian-standard-self-test.mp4");
                    string warningPath = Path.Combine(Path.GetTempPath(), "zhenjian-warning-self-test.webm");
                    File.WriteAllBytes(standardPath, Encoding.ASCII.GetBytes("0000ftypisom0000avc10000mp4a"));
                    byte[] warningBytes = Encoding.ASCII.GetBytes("0000webmV_VP9A_OPUS");
                    warningBytes[0] = 0x1A;
                    warningBytes[1] = 0x45;
                    warningBytes[2] = 0xDF;
                    warningBytes[3] = 0xA3;
                    File.WriteAllBytes(warningPath, warningBytes);

                    InspectionResult standard = VideoInspector.Analyze(standardPath);
                    InspectionResult warning = VideoInspector.Analyze(warningPath);
                    bool passed = standard.Container == "MP4" && standard.VideoCodec == "H.264 / AVC" && standard.AudioCodec == "AAC" && standard.IsStandard
                        && warning.Container == "WebM" && warning.VideoCodec == "VP9" && warning.AudioCodec == "Opus" && !warning.IsStandard;
                    File.WriteAllText(args[1], passed ? "PASS" : "FAIL: standard=" + standard.Container + "/" + standard.VideoCodec + "; warning=" + warning.Container + "/" + warning.VideoCodec, Encoding.UTF8);
                    File.Delete(standardPath);
                    File.Delete(warningPath);
                    return passed ? 0 : 1;
                }
                catch (Exception error)
                {
                    File.WriteAllText(args[1], "FAIL: " + error, Encoding.UTF8);
                    return 2;
                }
            }

            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
