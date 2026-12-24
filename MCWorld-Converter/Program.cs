using System;
using System.IO;
using System.Windows.Forms;

namespace MCWorld_Converter
{
    internal static class Program
    {
        private const string HelpText =
            "Minecraft 中国版基岩存档转换器\n" +
            "\n" +
            "用法：\n" +
            "  \"Minecraft World Converter.exe\" <存档文件夹> <0|1> [--no-backup]\n" +
            "    0  解密（中国版 → 国际版）\n" +
            "    1  加密（国际版 → 中国版）\n" +
            "    --no-backup  转换前不备份将被修改的文件\n" +
            "  不带参数运行：弹出文件夹选择窗口。\n" +
            "  -h / --help：显示本帮助。\n";

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length == 0)
                    return RunInteractive();

                if (IsHelpRequest(args))
                {
                    Console.WriteLine(HelpText);
                    return 0;
                }

                CommandOptions options = ParseArguments(args);
                return RunConversion(options.TargetPath, options.Mode, options.CreateBackup, false);
            }
            catch (ArgumentException ex)
            {
                Console.Error.WriteLine("参数错误：" + ex.Message);
                Console.Error.WriteLine();
                Console.Error.WriteLine(HelpText);
                return 2;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("发生未处理的错误：" + ex);
                return 1;
            }
        }

        private static bool IsHelpRequest(string[] args)
        {
            if (args.Length != 1)
                return false;

            string value = args[0];
            return value == "-h" || value == "--help" || value == "/?" || value == "-?";
        }

        private static CommandOptions ParseArguments(string[] args)
        {
            if (args.Length < 2 || args.Length > 3)
                throw new ArgumentException("参数数量不正确，应为 <存档文件夹> <0|1> [--no-backup]。");

            string targetPath = args[0];
            if (!Directory.Exists(targetPath))
                throw new ArgumentException("指定的存档文件夹不存在：" + targetPath);

            ConversionMode mode;
            if (args[1] == "0")
                mode = ConversionMode.Decrypt;
            else if (args[1] == "1")
                mode = ConversionMode.Encrypt;
            else
                throw new ArgumentException("第二个参数必须是 0（解密）或 1（加密）。");

            bool createBackup = true;
            if (args.Length == 3)
            {
                if (args[2] == "--no-backup")
                    createBackup = false;
                else
                    throw new ArgumentException("无法识别的选项：" + args[2]);
            }

            return new CommandOptions(Path.GetFullPath(targetPath), mode, createBackup);
        }

        private static int RunInteractive()
        {
            Console.WriteLine("Minecraft 中国版基岩存档转换器");

            string targetPath;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择需要转换的存档文件夹（包含 level.dat 的文件夹）";
                dialog.ShowNewFolderButton = false;
                if (dialog.ShowDialog() != DialogResult.OK)
                    return 0;
                targetPath = dialog.SelectedPath;
            }

            ConversionMode? mode = PromptMode();
            if (!mode.HasValue)
                return 0;

            bool createBackup = PromptBackup();
            return RunConversion(Path.GetFullPath(targetPath), mode.Value, createBackup, true);
        }

        private static ConversionMode? PromptMode()
        {
            while (true)
            {
                Console.Write("请输入目标类型，0 为解密（中国版→国际版），1 为加密（国际版→中国版）：");
                string input = Console.ReadLine();
                if (input == null)
                    return null;

                input = input.Trim();
                if (input == "0")
                    return ConversionMode.Decrypt;
                if (input == "1")
                    return ConversionMode.Encrypt;

                Console.WriteLine("请输入 0 或 1。");
            }
        }

        private static bool PromptBackup()
        {
            while (true)
            {
                Console.Write("转换前是否备份将被修改的文件？(Y/n，默认 Y)：");
                string input = Console.ReadLine();
                if (input == null)
                    return true;

                input = input.Trim();
                if (input.Length == 0 ||
                    input.Equals("y", StringComparison.OrdinalIgnoreCase) ||
                    input.Equals("yes", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (input.Equals("n", StringComparison.OrdinalIgnoreCase) ||
                    input.Equals("no", StringComparison.OrdinalIgnoreCase))
                    return false;

                Console.WriteLine("请输入 Y 或 n。");
            }
        }

        private static int RunConversion(string targetPath, ConversionMode mode, bool createBackup, bool interactive)
        {
            ConversionLogger log = new ConversionLogger();
            try
            {
                log.Info("目标存档：" + targetPath);
                log.Info("模式：" + (mode == ConversionMode.Decrypt ? "解密（中国版 → 国际版）" : "加密（国际版 → 中国版）") +
                         "，备份：" + (createBackup ? "开" : "关"));
                if (!log.FileLoggingEnabled)
                    Console.Error.WriteLine("无法写入日志文件，本次仅输出到控制台。");

                WorldConverter converter = new WorldConverter(log, createBackup);
                ConversionSummary summary = converter.Convert(targetPath, mode);

                bool success = summary.Failed == 0;
                string message;
                if (summary.Converted == 0 && summary.Failed == 0)
                {
                    message = "没有找到需要处理的文件。";
                }
                else if (success)
                {
                    if (mode == ConversionMode.Decrypt)
                        message = "解密完成：成功 " + summary.Converted + " 个，跳过 " + summary.Skipped + " 个。\n" +
                                  "请将存档文件夹放入国际版游戏存档目录。";
                    else
                        message = "加密完成：成功 " + summary.Converted + " 个，跳过 " + summary.Skipped + " 个。\n" +
                                  "请将存档文件夹导入中国版。";
                }
                else
                {
                    message = "处理完成，但有 " + summary.Failed + " 个文件失败；成功 " + summary.Converted +
                              " 个，跳过 " + summary.Skipped + " 个。\n请查看日志：" + log.LogFilePath;
                }

                if (summary.BackupDirectory != null)
                    message += "\n备份目录：" + summary.BackupDirectory;
                message += "\n日志：" + log.LogFilePath;

                if (interactive)
                {
                    MessageBox.Show(message, success ? "完成" : "部分失败", MessageBoxButtons.OK,
                        success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                else
                {
                    Console.WriteLine(message);
                }

                return success ? 0 : 1;
            }
            catch (Exception ex)
            {
                log.Error("转换失败：" + ex.Message);
                if (interactive)
                {
                    MessageBox.Show("转换失败：" + ex.Message + "\n日志：" + log.LogFilePath, "失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                {
                    Console.Error.WriteLine("转换失败：" + ex.Message);
                }
                return 1;
            }
        }
    }

    internal sealed class CommandOptions
    {
        public string TargetPath { get; private set; }
        public ConversionMode Mode { get; private set; }
        public bool CreateBackup { get; private set; }

        public CommandOptions(string targetPath, ConversionMode mode, bool createBackup)
        {
            TargetPath = targetPath;
            Mode = mode;
            CreateBackup = createBackup;
        }
    }
}
