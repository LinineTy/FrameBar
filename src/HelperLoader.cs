using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace FrameBar
{
    /// <summary>
    /// The console helper is embedded in FrameBar.exe as a gzip resource. On
    /// first elevated run it is materialised once in a protected ProgramData
    /// directory and verified by SHA-256 on later runs.
    /// </summary>
    internal static class HelperLoader
    {
        private const string ResourceName = "FrameBar.Resources.presentmon.exe.gz";
        private const string HelperName = "PresentMon-2.6.1-x64.exe";
        private const long ExpectedLength = 980320;
        private const string ExpectedSha256 = "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";

        public static string EnsureExtracted()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FrameBar");
            Directory.CreateDirectory(dir);
            HardenDirectory(dir);
            string path = Path.Combine(dir, HelperName);
            if (IsValidHelper(path)) return path;

            string temp = Path.Combine(dir, HelperName + ".tmp-" + Process.GetCurrentProcess().Id);
            try
            {
                using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
                {
                    if (resource == null)
                        throw new InvalidOperationException("内置采集组件缺失，请重新构建 FrameBar。");
                    using (var gzip = new GZipStream(resource, CompressionMode.Decompress))
                    using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        gzip.CopyTo(output);
                    }
                }
                File.Copy(temp, path, true);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }

            if (!IsValidHelper(path))
                throw new InvalidOperationException("FPS 采集组件校验失败。");
            return path;
        }

        private static bool IsValidHelper(string path)
        {
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists || info.Length != ExpectedLength) return false;
                using (var sha = SHA256.Create())
                using (FileStream stream = File.OpenRead(path))
                {
                    byte[] hash = sha.ComputeHash(stream);
                    var sb = new System.Text.StringBuilder(hash.Length * 2);
                    foreach (byte b in hash) sb.Append(b.ToString("x2"));
                    return string.Equals(sb.ToString(), ExpectedSha256, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        }

        private static void HardenDirectory(string dir)
        {
            try
            {
                var di = new DirectoryInfo(dir);
                DirectorySecurity security = di.GetAccessControl();
                security.SetAccessRuleProtection(true, false);

                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
                security.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl,
                    inherit, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl,
                    inherit, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute,
                    inherit, PropagationFlags.None, AccessControlType.Allow));
                di.SetAccessControl(security);
            }
            catch
            {
                // If hardening is blocked by group policy, the helper still has
                // to pass its embedded SHA-256 verification before every run.
            }
        }
    }
}
