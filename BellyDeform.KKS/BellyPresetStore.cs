using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;

namespace BellyDeform
{
    /// <summary>
    /// 自定义预设存取：BepInEx\config\BellyDeform_presets\&lt;名称&gt;.txt。
    /// 纯文本一行一个 "参数名=值"（InvariantCulture），读取时逐项 Clamp，
    /// 缺省字段沿用默认值，后续新增参数时旧预设仍能读。
    /// </summary>
    internal static class BellyPresetStore
    {
        private static string RootDir
        {
            get { return Path.Combine(Paths.ConfigPath, "BellyDeform_presets"); }
        }

        internal static bool IsValidName(string name, out string cleaned)
        {
            cleaned = (name ?? "").Trim();
            char[] bad = Path.GetInvalidFileNameChars();
            for (int i = 0; i < bad.Length; i++)
                cleaned = cleaned.Replace(bad[i], '_');
            if (cleaned.Length == 0 || cleaned == "." || cleaned == "..")
                return false;
            return true;
        }

        private static string PathOf(string name)
        {
            return Path.Combine(RootDir, name + ".txt");
        }

        internal static bool Exists(string name)
        {
            try { return File.Exists(PathOf(name)); }
            catch { return false; }
        }

        internal static void Save(string name, BellySettings s)
        {
            Directory.CreateDirectory(RootDir);
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# BellyDeform preset v1");
            foreach (BellyParam p in Enum.GetValues(typeof(BellyParam)))
            {
                sb.Append(p.ToString());
                sb.Append('=');
                sb.AppendLine(s.Get(p).ToString("R", CultureInfo.InvariantCulture));
            }
            File.WriteAllText(PathOf(name), sb.ToString(), Encoding.UTF8);
        }

        internal static bool Load(string name, out BellySettings s)
        {
            s = BellySettings.Default();
            try
            {
                string path = PathOf(name);
                if (!File.Exists(path))
                    return false;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line[0] == '#')
                        continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                        continue;
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    float f;
                    if (!float.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                        continue;
                    BellyParam p;
                    if (Enum.TryParse(key, true, out p) && Enum.IsDefined(typeof(BellyParam), p))
                        s.Set(p, BellyDeformer.ClampParam(p, f));
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static List<string> List()
        {
            List<string> names = new List<string>();
            try
            {
                if (Directory.Exists(RootDir))
                {
                    string[] files = Directory.GetFiles(RootDir, "*.txt");
                    for (int i = 0; i < files.Length; i++)
                        names.Add(Path.GetFileNameWithoutExtension(files[i]));
                }
            }
            catch
            {
                // 目录不可读时当作没有预设
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        internal static void Delete(string name)
        {
            try { File.Delete(PathOf(name)); }
            catch { }
        }
    }
}
