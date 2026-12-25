using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace FrameBar
{
    /// <summary>
    /// The console helper is embedded in FrameBar.exe as a gzip resource. On
    /// first elevated run it is materialised in a protected ProgramData
    /// directory. Every run hashes an open read-only handle and keeps that
    /// handle locked against writers/deleters until the capture process exits,
    /// so the executable started is the exact bytes that were verified.
    /// </summary>
    internal static class HelperLoader
    {
        private const string ResourceName = "FrameBar.Resources.presentmon.exe.gz";
        private const string HelperName = "PresentMon-2.6.1-x64.exe";
        private const long ExpectedLength = 980320;
        private const string ExpectedSha256 = "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";
        private const uint MoveFileReplaceExisting = 0x1;
        private const uint MoveFileWriteThrough = 0x8;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string existingFileName, string newFileName, uint flags);

        /// <summary>
        /// Makes sure the helper is present, verifies its embedded digest and
        /// returns a read-only handle that denies write/delete sharing. The
        /// caller owns the returned stream and must keep it alive while the
        /// helper process exists.
        /// </summary>
        public static FileStream OpenVerified(out string path)
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FrameBar");
            try
            {
                Directory.CreateDirectory(dir);
                FileAttributes attributes = File.GetAttributes(dir);
                if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                    (attributes & FileAttributes.Directory) == 0)
                    throw new InvalidOperationException("FPS 采集组件目录不是普通目录，已拒绝使用。");
                HardenDirectory(dir);
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("无法准备 FPS 采集组件目录：" + ex.Message, ex);
            }

            path = Path.Combine(dir, HelperName);
            FileStream verified = TryOpenVerified(path);
            if (verified != null) return verified;

            try
            {
                Extract(dir, path);
            }
            catch (Exception ex)
            {
                // Another elevated FrameBar session may have installed the
                // same bytes between our first check and the atomic move.
                FileStream concurrent = TryOpenVerified(path);
                if (concurrent != null) return concurrent;
                throw new InvalidOperationException("无法更新 FPS 采集组件：" + ex.Message, ex);
            }

            verified = TryOpenVerified(path);
            if (verified != null) return verified;
            throw new InvalidOperationException("FPS 采集组件校验失败。");
        }

        private static void Extract(string dir, string path)
        {
            string temp = Path.Combine(dir, HelperName + ".tmp-" +
                Process.GetCurrentProcess().Id.ToString() + "-" + Guid.NewGuid().ToString("N"));
            bool moved = false;
            try
            {
                using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
                {
                    if (resource == null)
                        throw new InvalidOperationException("内置采集组件缺失，请重新构建 FrameBar。");
                    using (var gzip = new GZipStream(resource, CompressionMode.Decompress))
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 65536, FileOptions.SequentialScan))
                    {
                        gzip.CopyTo(output);
                    }
                }

                // Verify the freshly written file before it replaces anything.
                // The returned guard also pins these exact bytes while moved.
                using (FileStream check = TryOpenVerified(temp))
                {
                    if (check == null) throw new InvalidOperationException("释放后的采集组件校验失败。");
                }
                if (!MoveFileEx(temp, path, MoveFileReplaceExisting | MoveFileWriteThrough))
                {
                    int error = Marshal.GetLastWin32Error();
                    throw new IOException("替换采集组件失败（Win32=" + error.ToString() + "）。");
                }
                moved = true;
            }
            finally
            {
                if (!moved)
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                }
            }
        }

        /// <summary>
        /// Opens the file without sharing write or delete, then hashes that
        /// same handle. A failed check returns null and closes the handle.
        /// </summary>
        private static FileStream TryOpenVerified(string path)
        {
            FileStream stream = null;
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0)
                    return null;
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                    65536, FileOptions.SequentialScan);
                if (stream.Length != ExpectedLength)
                {
                    stream.Dispose();
                    return null;
                }
                using (var sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(stream);
                    var sb = new System.Text.StringBuilder(hash.Length * 2);
                    foreach (byte b in hash) sb.Append(b.ToString("x2"));
                    if (!string.Equals(sb.ToString(), ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        stream.Dispose();
                        return null;
                    }
                }
                return stream;
            }
            catch
            {
                if (stream != null)
                {
                    try { stream.Dispose(); } catch { }
                }
                return null;
            }
        }

        /// <summary>
        /// Replaces inherited or stale access with a small, inherited DACL and
        /// makes Administrators the owner. Failure is fatal to FPS capture: an
        /// unprotected helper directory would let another account swap the
        /// executable between verification and launch.
        /// </summary>
        internal static void HardenDirectory(string dir)
        {
            try
            {
                var info = new DirectoryInfo(dir);
                if (!info.Exists)
                    throw new DirectoryNotFoundException("目录不存在：" + dir);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("FPS 采集组件目录不是普通目录，已拒绝使用。");
                var security = new DirectorySecurity();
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

                // Directory.CreateDirectory under an elevated administrator
                // normally already produces an Administrators owner; do not
                // request SeRestorePrivilege in that common case. Only a
                // pre-existing directory owned by someone else needs taking
                // ownership, and failure then deliberately aborts capture.
                SecurityIdentifier currentOwner = info.GetAccessControl(AccessControlSections.Owner)
                    .GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                bool trustedOwner = currentOwner != null &&
                    (currentOwner.Equals(system) || currentOwner.Equals(admins));
                if (!trustedOwner) security.SetOwner(admins);
                info.SetAccessControl(security);

                DirectorySecurity applied = info.GetAccessControl(AccessControlSections.Access |
                    AccessControlSections.Owner);
                SecurityIdentifier ownerAfter = applied.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
                bool ownerNowTrusted = ownerAfter != null &&
                    (ownerAfter.Equals(system) || ownerAfter.Equals(admins));
                if (!applied.AreAccessRulesProtected || !ownerNowTrusted)
                    throw new InvalidOperationException("FPS 采集组件目录的权限未能加固，已拒绝使用。");
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("无法保护 FPS 采集组件目录：" + ex.Message, ex);
            }
        }
    }
}
