using System;
using System.IO;
using System.Text;

namespace MCWorld_Converter
{
    internal sealed class ConversionLogger
    {
        private readonly object _writeLock = new object();
        private readonly string _logFilePath;
        private bool _fileLoggingEnabled;

        public ConversionLogger()
        {
            string primaryPath = Path.Combine(Environment.CurrentDirectory, "ConvertLog.txt");
            string fallbackPath = Path.Combine(Path.GetTempPath(), "MCWorld-Converter.log");

            if (TryResetFile(primaryPath))
            {
                _logFilePath = primaryPath;
                _fileLoggingEnabled = true;
            }
            else if (TryResetFile(fallbackPath))
            {
                _logFilePath = fallbackPath;
                _fileLoggingEnabled = true;
            }
            else
            {
                _logFilePath = primaryPath;
                _fileLoggingEnabled = false;
            }
        }

        public string LogFilePath { get { return _logFilePath; } }
        public bool FileLoggingEnabled { get { return _fileLoggingEnabled; } }

        public void Info(string message)
        {
            Write(message, false);
        }

        public void Warn(string message)
        {
            Write(message, true);
        }

        public void Error(string message)
        {
            Write(message, true);
        }

        private static bool TryResetFile(string path)
        {
            try
            {
                File.WriteAllText(path, string.Empty, new UTF8Encoding(false));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Write(string message, bool writeToError)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message;

            lock (_writeLock)
            {
                if (writeToError)
                    Console.Error.WriteLine(line);
                else
                    Console.WriteLine(line);

                if (!_fileLoggingEnabled)
                    return;

                try
                {
                    File.AppendAllText(_logFilePath, line + Environment.NewLine, new UTF8Encoding(false));
                }
                catch (Exception)
                {
                    _fileLoggingEnabled = false;
                    Console.Error.WriteLine("[日志] 无法写入日志文件 " + _logFilePath + "，后续仅输出到控制台。");
                }
            }
        }
    }
}
