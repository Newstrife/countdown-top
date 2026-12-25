using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CountdownTop
{
    /// <summary>
    /// 记住上次使用的时长、窗口位置和显示偏好。
    /// 优先保存在 exe 同目录（绿色便携）；目录不可写时退回用户本地目录。
    /// </summary>
    internal sealed class AppSettings
    {
        public const string FileName = "countdown.ini";
        public const int MaxDurationSeconds = 99 * 3600 + 59 * 60 + 59;

        public int DurationSeconds = 25 * 60;
        public double Left = double.NaN;
        public double Top = double.NaN;
        public double Opacity = 1.0;
        public double Scale = 1.0;
        public bool Topmost = true;
        public bool Sound = true;
        public bool Mini = false;

        private static string _path;
        private static bool _pathResolved;

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                string path = ResolvePath();
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        int index = line.IndexOf('=');
                        if (index <= 0) continue;
                        settings.Apply(line.Substring(0, index).Trim(), line.Substring(index + 1).Trim());
                    }
                }
            }
            catch (Exception)
            {
                // 配置文件读不出来就用默认值
            }
            settings.Normalize();
            return settings;
        }

        public void Save()
        {
            string text = BuildText();
            string path = ResolvePath();
            if (TryWrite(path, text)) return;

            string fallback = FallbackPath;
            if (string.Equals(path, fallback, StringComparison.OrdinalIgnoreCase)) return;
            _path = fallback;
            TryWrite(fallback, text);
        }

        private static string SidecarPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FileName); }
        }

        private static string FallbackPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CountdownTop",
                    FileName);
            }
        }

        private static string ResolvePath()
        {
            if (_pathResolved) return _path;
            _pathResolved = true;

            string sidecar = SidecarPath;
            if (File.Exists(sidecar)) { _path = sidecar; return _path; }

            string fallback = FallbackPath;
            if (File.Exists(fallback)) { _path = fallback; return _path; }

            _path = sidecar;
            return _path;
        }

        private string BuildText()
        {
            var sb = new StringBuilder();
            sb.Append("duration=").Append(DurationSeconds.ToString(CultureInfo.InvariantCulture)).AppendLine();
            sb.Append("left=").Append(Left.ToString("R", CultureInfo.InvariantCulture)).AppendLine();
            sb.Append("top=").Append(Top.ToString("R", CultureInfo.InvariantCulture)).AppendLine();
            sb.Append("opacity=").Append(Opacity.ToString("R", CultureInfo.InvariantCulture)).AppendLine();
            sb.Append("scale=").Append(Scale.ToString("R", CultureInfo.InvariantCulture)).AppendLine();
            sb.Append("topmost=").Append(Topmost ? "1" : "0").AppendLine();
            sb.Append("sound=").Append(Sound ? "1" : "0").AppendLine();
            sb.Append("mini=").Append(Mini ? "1" : "0").AppendLine();
            return sb.ToString();
        }

        private static bool TryWrite(string path, string text)
        {
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                File.WriteAllText(path, text, new UTF8Encoding(false));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Apply(string key, string value)
        {
            switch (key)
            {
                case "duration":
                    {
                        int v;
                        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) DurationSeconds = v;
                        break;
                    }
                case "left":
                    {
                        double v;
                        if (TryParseDouble(value, out v)) Left = v;
                        break;
                    }
                case "top":
                    {
                        double v;
                        if (TryParseDouble(value, out v)) Top = v;
                        break;
                    }
                case "opacity":
                    {
                        double v;
                        if (TryParseDouble(value, out v)) Opacity = v;
                        break;
                    }
                case "scale":
                    {
                        double v;
                        if (TryParseDouble(value, out v)) Scale = v;
                        break;
                    }
                case "topmost":
                    {
                        bool v;
                        if (TryParseBool(value, out v)) Topmost = v;
                        break;
                    }
                case "sound":
                    {
                        bool v;
                        if (TryParseBool(value, out v)) Sound = v;
                        break;
                    }
                case "mini":
                    {
                        bool v;
                        if (TryParseBool(value, out v)) Mini = v;
                        break;
                    }
            }
        }

        private void Normalize()
        {
            if (DurationSeconds < 1) DurationSeconds = 1;
            if (DurationSeconds > MaxDurationSeconds) DurationSeconds = MaxDurationSeconds;
            if (double.IsNaN(Opacity) || Opacity < 0.0 || Opacity > 1.0) Opacity = 1.0;
            if (double.IsNaN(Scale) || Scale < 0.5 || Scale > 3.0) Scale = 1.0;
            if (double.IsInfinity(Left)) Left = double.NaN;
            if (double.IsInfinity(Top)) Top = double.NaN;
        }

        private static bool TryParseDouble(string value, out double result)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result)
                   && !double.IsNaN(result) && !double.IsInfinity(result);
        }

        private static bool TryParseBool(string value, out bool result)
        {
            if (value == "1") { result = true; return true; }
            if (value == "0") { result = false; return true; }
            result = false;
            return false;
        }
    }
}
