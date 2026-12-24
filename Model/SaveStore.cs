using System;
using System.IO;
using System.Text.Json;

namespace DesktopSpider.Model
{
    /// <summary>Atomic JSON persistence in %LOCALAPPDATA%\DesktopSpider.</summary>
    public static class SaveStore
    {
        public static readonly string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DesktopSpider");
        public static readonly string FilePath = Path.Combine(Folder, "spider.json");
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals
        };

        public static SaveData Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var data = JsonSerializer.Deserialize<SaveData>(File.ReadAllText(FilePath), Options);
                    if (data != null) return data;
                }
            }
            catch (Exception ex)
            {
                Log("Load failed: " + ex.Message);
                try { File.Copy(FilePath, FilePath + ".corrupt", true); } catch { }
            }
            return null;
        }

        public static void Save(SaveData data)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                data.LastSaved = DateTime.Now;
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(data, Options));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
            }
            catch (Exception ex) { Log("Save failed: " + ex.Message); }
        }

        public static void Log(string text)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string p = Path.Combine(Folder, "log.txt");
                var fi = new FileInfo(p);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
            }
            catch { }
        }
    }
}
