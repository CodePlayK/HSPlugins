using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;
using BepInEx;

namespace PapapaAudio
{
    /// <summary>
    /// 全局音频库：导入的文件复制到 UserData/PapapaAudio/audio/，元数据存 library.xml。
    /// 所有场景共用同一个库；场景关键帧只存库 id 引用，不复制数据。
    /// </summary>
    public static class PapapaLibrary
    {
        private static readonly XmlSerializer _serializer = new XmlSerializer(typeof(PapapaLibraryData));

        /// <summary>库根目录（&lt;游戏&gt;/UserData/PapapaAudio）。</summary>
        public static string RootDir { get; } = Path.GetFullPath(Path.Combine(Paths.BepInExRootPath, "..", "UserData", "PapapaAudio"));

        /// <summary>音频文件存放目录。</summary>
        public static string AudioDir => Path.Combine(RootDir, "audio");

        private static string LibraryPath => Path.Combine(RootDir, "library.xml");

        /// <summary>当前库数据（文件列表 + 全局设置）。</summary>
        public static PapapaLibraryData Data { get; private set; } = new PapapaLibraryData();

        /// <summary>从磁盘加载库；文件不存在或损坏时使用默认数据。</summary>
        public static void Load()
        {
            try
            {
                if (File.Exists(LibraryPath))
                    using (Stream stream = File.OpenRead(LibraryPath))
                        Data = (PapapaLibraryData)_serializer.Deserialize(stream);
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 音频库加载失败，使用默认库：{e}");
            }
            if (Data == null)
                Data = new PapapaLibraryData();
            try
            {
                Directory.CreateDirectory(AudioDir);
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 无法创建音频目录 {AudioDir}：{e}");
            }
        }

        /// <summary>把库数据写回磁盘。</summary>
        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(RootDir);
                using (Stream stream = File.Create(LibraryPath))
                    _serializer.Serialize(stream, Data);
            }
            catch (Exception e)
            {
                PapapaAudioPlugin.Log.LogError($"[Papapa] 音频库保存失败：{e}");
            }
        }

        /// <summary>按 id 查找库文件。</summary>
        /// <param name="id">库条目 id。</param>
        /// <returns>对应条目，不存在时为 null。</returns>
        public static PapapaFile GetFile(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            return Data.files.Find(f => f.id == id);
        }

        /// <summary>把一批音频文件复制入库（仅支持 WAV/OGG）。</summary>
        /// <param name="paths">源文件路径列表。</param>
        /// <returns>成功导入的条目。</returns>
        public static List<PapapaFile> ImportFiles(IEnumerable<string> paths)
        {
            List<PapapaFile> imported = new List<PapapaFile>();
            foreach (string src in paths)
            {
                try
                {
                    string ext = Path.GetExtension(src).ToLowerInvariant();
                    if (ext != ".wav" && ext != ".ogg")
                    {
                        PapapaAudioPlugin.Log.LogWarning($"[Papapa] 跳过不支持的格式（仅支持 WAV/OGG）：{src}");
                        continue;
                    }
                    string id = Guid.NewGuid().ToString("N");
                    string destName = id + ext;
                    File.Copy(src, Path.Combine(AudioDir, destName), true);
                    PapapaFile file = new PapapaFile
                    {
                        id = id,
                        name = Path.GetFileNameWithoutExtension(src),
                        fileName = destName
                    };
                    Data.files.Add(file);
                    imported.Add(file);
                }
                catch (Exception e)
                {
                    PapapaAudioPlugin.Log.LogError($"[Papapa] 导入失败 {src}：{e}");
                }
            }
            if (imported.Count > 0)
                Save();
            return imported;
        }

        /// <summary>从库中删除条目（磁盘文件保留，避免破坏其它场景的引用；如需彻底清理请手动删除）。</summary>
        public static void DeleteEntry(string id)
        {
            PapapaFile file = GetFile(id);
            if (file == null)
                return;
            Data.files.RemoveAll(f => f.id == id);
            Save();
            PapapaManager.DropClip(id);
        }

        /// <summary>重命名库条目。</summary>
        public static void RenameFile(string id, string newName)
        {
            PapapaFile file = GetFile(id);
            if (file == null)
                return;
            file.name = string.IsNullOrWhiteSpace(newName) ? file.name : newName.Trim();
            Save();
        }

        /// <summary>取库文件在音频目录内的完整路径。</summary>
        public static string GetAudioPath(PapapaFile file)
        {
            if (file == null || string.IsNullOrEmpty(file.fileName))
                return null;
            return Path.Combine(AudioDir, file.fileName);
        }
    }
}
