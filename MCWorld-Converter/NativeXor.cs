using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MCWorld_Converter
{
    /// <summary>
    /// 对 XOREncryptDLL.dll 的托管封装。
    /// check_file_is_encrypt 和 encrypt_file 会把路径按 UTF-8 转换为宽字符后打开文件；
    /// decrypt_file 内部同时使用窄字符文件流和 UTF-8 转宽字符的辅助函数，
    /// 无法处理非 ASCII 路径。因此解密时切换到存档所在目录，传入 ASCII 相对文件名。
    /// </summary>
    internal static class NativeXor
    {
        private const string NativeDll = "XOREncryptDLL.dll";
        // XOREncryptDLL 通过 ucrt 的 malloc 分配返回缓冲区，必须用同一个 CRT 的 free 释放，
        // 不能用 Marshal.FreeHGlobal（LocalFree），否则堆对象不匹配。
        private const string CrtHeapDll = "api-ms-win-crt-heap-l1-1-0.dll";
        private const string TempSuffix = ".mcwctmp";

        [DllImport(NativeDll, EntryPoint = "check_file_is_encrypt", CallingConvention = CallingConvention.Cdecl)]
        private static extern int CheckFileIsEncrypt(IntPtr src);

        [DllImport(NativeDll, EntryPoint = "decrypt_file", CallingConvention = CallingConvention.Cdecl)]
        private static extern int DecryptFile(IntPtr src, int srcLength, out IntPtr buffer, out int length);

        [DllImport(NativeDll, EntryPoint = "encrypt_file", CallingConvention = CallingConvention.Cdecl)]
        private static extern int EncryptFile(IntPtr src, int srcLength, out IntPtr buffer, out int length);

        [DllImport(CrtHeapDll, EntryPoint = "free", CallingConvention = CallingConvention.Cdecl)]
        private static extern void CrtFree(IntPtr pointer);

        public static bool IsEncrypted(string path)
        {
            int unusedLength;
            byte[] pathBytes = CreatePathBytes(path, out unusedLength);
            GCHandle handle = GCHandle.Alloc(pathBytes, GCHandleType.Pinned);
            try
            {
                return CheckFileIsEncrypt(handle.AddrOfPinnedObject()) == 1;
            }
            finally
            {
                handle.Free();
            }
        }

        /// <summary>
        /// 调用 DLL 完成加密或解密，返回 DLL 生成的新文件路径。
        /// </summary>
        public static string Transform(string path, bool encrypt)
        {
            if (encrypt || IsAscii(path))
                return InvokeNative(path, encrypt);

            return InvokeDecryptWithRelativeAsciiName(path);
        }

        private static string InvokeNative(string path, bool encrypt)
        {
            int pathLength;
            byte[] pathBytes = CreatePathBytes(path, out pathLength);

            IntPtr buffer = IntPtr.Zero;
            int resultLength = 0;
            int returnCode;
            GCHandle handle = GCHandle.Alloc(pathBytes, GCHandleType.Pinned);
            try
            {
                IntPtr pathPointer = handle.AddrOfPinnedObject();
                returnCode = encrypt
                    ? EncryptFile(pathPointer, pathLength, out buffer, out resultLength)
                    : DecryptFile(pathPointer, pathLength, out buffer, out resultLength);

                if (returnCode != 0)
                    throw new InvalidOperationException((encrypt ? "加密" : "解密") + "失败，错误码：" + returnCode);

                if (buffer == IntPtr.Zero || resultLength <= 0)
                    throw new InvalidOperationException((encrypt ? "加密" : "解密") + "没有返回结果。");

                byte[] result = new byte[resultLength];
                Marshal.Copy(buffer, result, 0, resultLength);

                int end = Array.IndexOf(result, (byte)0);
                int length = end >= 0 ? end : result.Length;
                if (length == 0)
                    throw new InvalidOperationException((encrypt ? "加密" : "解密") + "返回了空路径。");

                return Encoding.UTF8.GetString(result, 0, length);
            }
            finally
            {
                handle.Free();
                if (buffer != IntPtr.Zero)
                    CrtFree(buffer);
            }
        }

        /// <summary>
        /// decrypt_file 无法处理非 ASCII 路径。切换到文件所在目录并使用 ASCII 相对文件名，
        /// 这样 DLL 的窄字符路径和 UTF-8 路径都会指向同一个文件。
        /// </summary>
        private static string InvokeDecryptWithRelativeAsciiName(string path)
        {
            string directory = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(directory))
                throw new NotSupportedException("无法处理没有目录部分的路径：" + path);

            string fileName = Path.GetFileName(path);
            string nativeFileName;
            string tempInput = null;
            string oldDirectory = Environment.CurrentDirectory;
            bool changedDirectory = false;

            try
            {
                if (!IsAscii(fileName))
                {
                    nativeFileName = ".mcwc_dec_" + Guid.NewGuid().ToString("N") + TempSuffix;
                    tempInput = Path.Combine(directory, nativeFileName);
                    File.Copy(path, tempInput, false);
                }
                else
                {
                    nativeFileName = fileName;
                }

                Environment.CurrentDirectory = directory;
                changedDirectory = true;

                string result = InvokeNative(nativeFileName, false);
                if (!Path.IsPathRooted(result))
                    result = Path.GetFullPath(result);

                if (tempInput != null && PathsEqual(result, tempInput))
                {
                    // 极少数情况下 DLL 可能原地修改临时文件；先移走，避免返回前被清理。
                    string moved = Path.Combine(directory,
                        ".mcwc_dec_" + Guid.NewGuid().ToString("N") + TempSuffix);
                    File.Move(result, moved);
                    tempInput = null;
                    result = moved;
                }

                return result;
            }
            finally
            {
                if (changedDirectory)
                {
                    try
                    {
                        Environment.CurrentDirectory = oldDirectory;
                    }
                    catch (Exception)
                    {
                        // 恢复失败不应覆盖真正的转换错误。
                    }
                }

                if (tempInput != null)
                    TryDelete(tempInput);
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

        private static bool IsAscii(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] > 0x7F)
                    return false;
            }
            return true;
        }

        private static void TryDelete(string path)
        {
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

        /// <summary>
        /// 生成以 NUL 结尾、UTF-8 编码的路径字节数组。
        /// </summary>
        private static byte[] CreatePathBytes(string path, out int byteLength)
        {
            byte[] plain = Encoding.UTF8.GetBytes(path);
            if (!string.Equals(Encoding.UTF8.GetString(plain), path, StringComparison.Ordinal))
                throw new NotSupportedException("路径包含 UTF-8 编码无法表示的字符：" + path);

            byteLength = plain.Length;
            byte[] terminated = new byte[plain.Length + 1];
            Buffer.BlockCopy(plain, 0, terminated, 0, plain.Length);
            return terminated;
        }
    }
}
