using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WOLe.Provisioner.Services
{
    [SupportedOSPlatform("windows")]
    internal static class NetworkOperationLog
    {
        private const long MaxLogBytes = 1024 * 1024;
        private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
        private static readonly SecurityIdentifier SystemAccount = new(WellKnownSidType.LocalSystemSid, null);

        internal static string PathName => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "WOL-e", "Logs", "network.log");

        internal static void Write(string operation, string details) => WriteAt(PathName, operation, details);

        internal static void WriteAt(string path, string operation, string details)
        {
            string logs = Path.GetDirectoryName(path)!;
            string root = Path.GetDirectoryName(logs)!;
            using var rootHandle = OpenProtectedDirectory(root);
            using var logsHandle = OpenProtectedDirectory(logs);
            using var handle = OpenLogFile(path);
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            if (!GetFileInformationByHandle(handle, out var info))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            if ((info.Attributes & 0x400) != 0 || info.NumberOfLinks != 1)
                throw new IOException("Network log must not be a reparse point or have multiple hard links.");
            VerifySecurity(new FileInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner), false);
            if (details.Length > 200000) details = details.Substring(0, 200000) + "\n[Output truncated]";
            byte[] entry = new UTF8Encoding(false).GetBytes($"[{DateTimeOffset.Now:O}] {operation}\n{details}\n\n");
            using var stream = new FileStream(handle, FileAccess.Write);
            if (stream.Length + entry.Length > MaxLogBytes) stream.SetLength(0);
            stream.Seek(0, SeekOrigin.End);
            stream.Write(entry, 0, entry.Length);
        }

        private static SafeFileHandle OpenLogFile(string path)
        {
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor(
                "O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)", 1, out var descriptor, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr attributes = IntPtr.Zero;
            try
            {
                var security = new SecurityAttributes
                {
                    Length = Marshal.SizeOf<SecurityAttributes>(),
                    SecurityDescriptor = descriptor
                };
                attributes = Marshal.AllocHGlobal(security.Length);
                Marshal.StructureToPtr(security, attributes, false);
                return CreateFile(path, 0x40000000 | 0x80, 1, attributes, 4, 0x00200000, IntPtr.Zero);
            }
            finally
            {
                if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
                LocalFree(descriptor);
            }
        }

        private static SafeFileHandle OpenProtectedDirectory(string path)
        {
            var security = new DirectorySecurity();
            security.SetOwner(Administrators);
            security.SetAccessRuleProtection(true, false);
            foreach (var sid in new[] { Administrators, SystemAccount })
                security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).Create(security);

            var handle = CreateFile(path, 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            try
            {
                if (!GetFileInformationByHandle(handle, out var info))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if ((info.Attributes & 0x400) != 0)
                    throw new IOException("Network log directory must not be a reparse point.");
                VerifySecurity(new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access | AccessControlSections.Owner), true);
                return handle;
            }
            catch
            {
                handle.Dispose();
                throw;
            }
        }

        private static void VerifySecurity(FileSystemSecurity security, bool requireProtectedAcl)
        {
            var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
            if (owner == null || !IsTrusted(owner) || (requireProtectedAcl && !security.AreAccessRulesProtected))
                throw new UnauthorizedAccessException("Network log location is not protected.");
            foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
                if (rule.AccessControlType == AccessControlType.Allow && !IsTrusted((SecurityIdentifier)rule.IdentityReference))
                    throw new UnauthorizedAccessException("Network log location grants access to an untrusted account.");
        }

        private static bool IsTrusted(SecurityIdentifier sid) => sid.Equals(Administrators) || sid.Equals(SystemAccount);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
            uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW")]
        private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(
            string text, uint revision, out IntPtr descriptor, out uint size);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        [StructLayout(LayoutKind.Sequential)]
        private struct SecurityAttributes
        {
            internal int Length;
            internal IntPtr SecurityDescriptor;
            [MarshalAs(UnmanagedType.Bool)] internal bool InheritHandle;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FileInformation
        {
            internal uint Attributes;
            internal uint CreationTimeLow;
            internal uint CreationTimeHigh;
            internal uint LastAccessTimeLow;
            internal uint LastAccessTimeHigh;
            internal uint LastWriteTimeLow;
            internal uint LastWriteTimeHigh;
            internal uint VolumeSerialNumber;
            internal uint FileSizeHigh;
            internal uint FileSizeLow;
            internal uint NumberOfLinks;
            internal uint FileIndexHigh;
            internal uint FileIndexLow;
        }
    }
}
