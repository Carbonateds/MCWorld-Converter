using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;

namespace MCWorld_Converter
{
    internal enum ConversionMode
    {
        Decrypt = 0,
        Encrypt = 1
    }

    internal sealed class ConversionSummary
    {
        public int FilesScanned { get; set; }
        public int FilesMatched { get; set; }
        public int Converted { get; set; }
        public int Failed { get; set; }
        public int Skipped { get; set; }
        public string BackupDirectory { get; set; }
    }

    internal sealed class WorldConverter
    {
        private const string BackupMarker = "_mcworld_backup_";
        private const string TempExtension = ".mcwctmp";

        private readonly ConversionLogger _log;
        private readonly bool _createBackup;
        private string _root;
        private string _backupDirectory;

        public WorldConverter(ConversionLogger log, bool createBackup)
        {
            _log = log;
            _createBackup = createBackup;
        }

        public ConversionSummary Convert(string rootPath, ConversionMode mode)
        {
            _root = Path.GetFullPath(rootPath);
            _backupDirectory = null;

            ConversionSummary summary = new ConversionSummary();
            List<string> files = EnumerateFiles(_root);
            summary.FilesScanned = files.Count;
            _log.Info("已扫描 " + files.Count + " 个文件。");

            bool encrypt = mode == ConversionMode.Encrypt;
            List<string> targets = new List<string>();
            HashSet<string> encryptedWorldDirectories =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string file in files)
            {
                if (encrypt)
                {
                    if (!IsEncryptTarget(file))
                        continue;

                    bool alreadyEncrypted;
                    try
                    {
                        alreadyEncrypted = NativeXor.IsEncrypted(file);
                    }
                    catch (Exception ex)
                    {
                        summary.Failed++;
                        _log.Error("检查文件失败：" + GetRelativePath(file) + "（" + ex.Message + "）");
                        continue;
                    }

                    if (alreadyEncrypted)
                    {
                        summary.Skipped++;
                        _log.Info("已加密，跳过：" + GetRelativePath(file));
                        string worldDirectory = GetWorldDirectory(file);
                        if (worldDirectory != null)
                            encryptedWorldDirectories.Add(worldDirectory);
                        continue;
                    }
                }
                else
                {
                    bool encrypted;
                    try
                    {
                        encrypted = NativeXor.IsEncrypted(file);
                    }
                    catch (Exception ex)
                    {
                        summary.Failed++;
                        _log.Error("检查文件失败：" + GetRelativePath(file) + "（" + ex.Message + "）");
                        continue;
                    }

                    if (!encrypted)
                        continue;
                }

                targets.Add(file);
            }

            summary.FilesMatched = targets.Count;
            if (targets.Count == 0)
            {
                if (encrypt && summary.Skipped > 0)
                    _log.Info("db 目录下的文件均已加密，无需再次加密。");
                else
                    _log.Warn(encrypt
                        ? "没有在 db 目录下找到需要加密的 .ldb / CURRENT / MANIFEST 文件。请确认选择的是存档根目录。"
                        : "没有找到需要解密的文件。");
            }
            else
            {
                _log.Info((encrypt ? "开始加密 " : "开始解密 ") + targets.Count + " 个文件。");
                for (int i = 0; i < targets.Count; i++)
                {
                    string file = targets[i];
                    string relativePath = GetRelativePath(file);
                    _log.Info("[" + (i + 1) + "/" + targets.Count + "] " +
                              (encrypt ? "加密：" : "解密：") + relativePath);

                    string error;
                    if (TryConvertFile(file, encrypt, out error))
                    {
                        summary.Converted++;
                        _log.Info((encrypt ? "加密成功：" : "解密成功：") + relativePath);
                        if (encrypt)
                        {
                            string worldDirectory = GetWorldDirectory(file);
                            if (worldDirectory != null)
                                encryptedWorldDirectories.Add(worldDirectory);
                        }
                    }
                    else
                    {
                        summary.Failed++;
                        _log.Error((encrypt ? "加密失败：" : "解密失败：") + relativePath + "（" + error + "）");
                    }
                }
            }

            foreach (string worldDirectory in encryptedWorldDirectories)
            {
                EnsurePackMarkerFile(worldDirectory, "netease_world_behavior_packs.json");
                EnsurePackMarkerFile(worldDirectory, "netease_world_resource_packs.json");
            }

            summary.BackupDirectory = _backupDirectory;
            _log.Info("处理完成：成功 " + summary.Converted + " 个，失败 " + summary.Failed +
                      " 个，跳过 " + summary.Skipped + " 个。");
            if (_backupDirectory != null)
                _log.Info("备份保存在：" + _backupDirectory);

            return summary;
        }

        private List<string> EnumerateFiles(string root)
        {
            List<string> files = new List<string>();
            Stack<string> pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                string directory = pending.Pop();

                try
                {
                    foreach (string file in Directory.GetFiles(directory))
                    {
                        if (file.IndexOf(TempExtension, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _log.Warn("跳过残留临时文件：" + GetRelativePath(file));
                            continue;
                        }
                        files.Add(file);
                    }
                }
                catch (Exception ex)
                {
                    if (!IsRecoverable(ex))
                        throw;
                    _log.Warn("无法读取目录：" + directory + "（" + ex.Message + "）");
                }

                string[] subdirectories;
                try
                {
                    subdirectories = Directory.GetDirectories(directory);
                }
                catch (Exception ex)
                {
                    if (!IsRecoverable(ex))
                        throw;
                    _log.Warn("无法列出子目录：" + directory + "（" + ex.Message + "）");
                    continue;
                }

                foreach (string subdirectory in subdirectories)
                {
                    string name = Path.GetFileName(subdirectory);
                    if (name.IndexOf(BackupMarker, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        _log.Warn("跳过备份目录：" + GetRelativePath(subdirectory));
                        continue;
                    }

                    try
                    {
                        if ((File.GetAttributes(subdirectory) & FileAttributes.ReparsePoint) != 0)
                        {
                            _log.Warn("跳过符号链接或目录联接：" + GetRelativePath(subdirectory));
                            continue;
                        }
                    }
                    catch (Exception ex)
                    {
                        if (!IsRecoverable(ex))
                            throw;
                        _log.Warn("无法读取目录属性：" + subdirectory + "（" + ex.Message + "）");
                        continue;
                    }

                    pending.Push(subdirectory);
                }
            }

            return files;
        }

        private static bool IsRecoverable(Exception ex)
        {
            return ex is UnauthorizedAccessException || ex is IOException || ex is SecurityException;
        }

        /// <summary>
        /// 只有存档 db 目录下的 LevelDB 文件需要加密（与网易官方范围一致）。
        /// </summary>
        private static bool IsEncryptTarget(string filePath)
        {
            string directoryName = Path.GetFileName(Path.GetDirectoryName(filePath));
            if (!string.Equals(directoryName, "db", StringComparison.OrdinalIgnoreCase))
                return false;

            string fileName = Path.GetFileName(filePath);
            string extension = Path.GetExtension(filePath);
            if (fileName.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                return false;

            return string.Equals(extension, ".ldb", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "CURRENT", StringComparison.OrdinalIgnoreCase) ||
                   fileName.StartsWith("MANIFEST", StringComparison.OrdinalIgnoreCase);
        }

        private bool TryConvertFile(string path, bool encrypt, out string error)
        {
            error = null;

            if (_createBackup)
            {
                try
                {
                    BackupFile(path);
                }
                catch (Exception ex)
                {
                    error = "创建备份失败：" + ex.Message;
                    return false;
                }
            }

            string nativeResultPath = null;
            string localTempPath = null;
            try
            {
                nativeResultPath = NativeXor.Transform(path, encrypt);
                if (!File.Exists(nativeResultPath))
                    throw new FileNotFoundException("转换程序返回的文件不存在：" + nativeResultPath);

                if (PathsEqual(nativeResultPath, path))
                {
                    // DLL 直接原地修改了文件；不能把它当临时文件删除。
                    nativeResultPath = null;
                    return true;
                }

                string directory = Path.GetDirectoryName(path);
                localTempPath = Path.Combine(directory,
                    "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + TempExtension);

                File.Copy(nativeResultPath, localTempPath, false);
                ReplaceFile(localTempPath, path);
                localTempPath = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                TryDelete(localTempPath);
                TryDelete(nativeResultPath);
            }
        }

        private static bool PathsEqual(string firstPath, string secondPath)
        {
            try
            {
                return string.Equals(Path.GetFullPath(firstPath), Path.GetFullPath(secondPath),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                return string.Equals(firstPath, secondPath, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static void ReplaceFile(string tempPath, string destinationPath)
        {
            if (!File.Exists(destinationPath))
            {
                File.Move(tempPath, destinationPath);
                return;
            }

            try
            {
                File.Replace(tempPath, destinationPath, null);
            }
            catch (IOException)
            {
                // 某些文件系统不支持原子替换，退回到覆盖复制。
                File.Copy(tempPath, destinationPath, true);
                TryDelete(tempPath);
            }
        }

        private void BackupFile(string file)
        {
            if (_backupDirectory == null)
            {
                _backupDirectory = CreateBackupDirectory();
                _log.Info("备份目录：" + _backupDirectory);
            }

            string relativePath = GetRelativePath(file);
            string destination = Path.Combine(_backupDirectory, relativePath);
            string destinationDirectory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(destinationDirectory))
                Directory.CreateDirectory(destinationDirectory);

            File.Copy(file, destination, false);
        }

        private string CreateBackupDirectory()
        {
            string trimmedRoot = TrimDirectorySeparators(_root);
            string parent = Path.GetDirectoryName(trimmedRoot);
            string name = Path.GetFileName(trimmedRoot);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

            string basePath;
            if (string.IsNullOrEmpty(parent) || string.IsNullOrEmpty(name))
                basePath = Path.Combine(trimmedRoot, BackupMarker + stamp);
            else
                basePath = Path.Combine(parent, name + BackupMarker + stamp);

            string candidate = basePath;
            int suffix = 1;
            while (Directory.Exists(candidate) || File.Exists(candidate))
            {
                candidate = basePath + "-" + suffix;
                suffix++;
            }

            Directory.CreateDirectory(candidate);
            return candidate;
        }

        private void EnsurePackMarkerFile(string directory, string fileName)
        {
            string path = Path.Combine(directory, fileName);
            try
            {
                if (File.Exists(path))
                {
                    _log.Info("已存在 " + path + "，保留原内容。");
                    return;
                }

                File.WriteAllText(path, "null", new UTF8Encoding(false));
                _log.Info("已创建 " + path);
            }
            catch (Exception ex)
            {
                _log.Warn("无法创建 " + path + "：" + ex.Message);
            }
        }

        private static string GetWorldDirectory(string dbFilePath)
        {
            string dbDirectory = Path.GetDirectoryName(dbFilePath);
            if (string.IsNullOrEmpty(dbDirectory))
                return null;
            return Path.GetDirectoryName(dbDirectory);
        }

        private string GetRelativePath(string fullPath)
        {
            string root = TrimDirectorySeparators(_root);
            if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                string relative = fullPath.Substring(root.Length)
                    .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (relative.Length > 0)
                    return relative;
            }
            return fullPath;
        }

        private static string TrimDirectorySeparators(string path)
        {
            string root = Path.GetPathRoot(path);
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            // 保留 C:\ 或 \\server\share\ 这样的根路径。
            if (!string.IsNullOrEmpty(root) && trimmed.Length < root.Length)
                return root;
            return trimmed;
        }

        private static void TryDelete(string path)
        {
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception)
            {
                // 清理失败不影响转换结果，残留的 .mcwctmp 会在下次扫描时被跳过。
            }
        }
    }
}
