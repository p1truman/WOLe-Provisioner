using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace WOLe.Provisioner.Services
{
    /// <summary>
    /// Shared utilities for app-picker UI used in ActionSwitchPage and ShutdownActionMappingPage.
    /// </summary>
    internal static class AppPickerHelper
    {
        private const int FileBufferSize = 1024;
        private const int FileTitleBufferSize = 256;
        private const int OFN_PATHMUSTEXIST = 0x00000800;
        private const int OFN_FILEMUSTEXIST = 0x00001000;
        private const int OFN_EXPLORER = 0x00080000;
        private const int OFN_OVERWRITEPROMPT = 0x00000002;
        private const int OFN_NOCHANGEDIR = 0x00000008;

        /// <summary>
        /// Opens a file-open picker for executable or shortcut files.
        /// Returns the selected file path, or null if the user cancelled.
        /// </summary>
        internal static async Task<string?> PickExecutableAsync()
        {
            var hwnd = GetOwnerWindowHandle();

            try
            {
                var picker = new FileOpenPicker();
                if (hwnd != IntPtr.Zero)
                    WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

                picker.FileTypeFilter.Add(".exe");
                picker.FileTypeFilter.Add(".lnk");

                StorageFile? file = await picker.PickSingleFileAsync();
                return file?.Path;
            }
            catch (COMException)
            {
                // Fallback for environments where WinRT picker intermittently fails with E_FAIL.
                return PickExecutableWithWin32Dialog(hwnd);
            }
        }

        private static IntPtr GetOwnerWindowHandle()
        {
            if (App.MainWindow is not null)
            {
                var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.MainWindow);
                if (hwnd != IntPtr.Zero)
                    return hwnd;
            }

            return GetForegroundWindow();
        }

        private static string? PickExecutableWithWin32Dialog(IntPtr hwndOwner)
        {
            var fileBuffer = Marshal.AllocHGlobal(FileBufferSize * sizeof(char));

            var dialog = new OPENFILENAME
            {
                hwndOwner = hwndOwner,
                lpstrFilter = "Executable and Shortcut Files (*.exe;*.lnk)\0*.exe;*.lnk\0All Files (*.*)\0*.*\0\0",
                lpstrFile = fileBuffer,
                Flags = OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST,
                lpstrDefExt = "exe"
            };

            try
            {
                Marshal.WriteInt16(fileBuffer, 0);
                return GetOpenFileName(dialog) ? Marshal.PtrToStringUni(fileBuffer) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(fileBuffer);
            }
        }

        internal static string? PickActionKeyFile(bool save)
        {
            const int bufferSize = 32768;
            IntPtr fileBuffer = Marshal.AllocHGlobal(bufferSize * sizeof(char));
            var dialog = new OPENFILENAME
            {
                hwndOwner = GetOwnerWindowHandle(),
                lpstrFilter = "WOL-e action key (*.wolekey)\0*.wolekey\0\0",
                lpstrFile = fileBuffer,
                nMaxFile = bufferSize,
                nFilterIndex = 1,
                Flags = OFN_EXPLORER | OFN_PATHMUSTEXIST | OFN_NOCHANGEDIR |
                        (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
                lpstrDefExt = "wolekey",
                lpstrTitle = save ? "Export WOL-e action key" : "Import WOL-e action key"
            };
            try
            {
                string initialName = save ? "WOL-e-action-key.wolekey" : "";
                char[] initialBuffer = (initialName + '\0').ToCharArray();
                Marshal.Copy(initialBuffer, 0, fileBuffer, initialBuffer.Length);
                bool selected = save ? GetSaveFileName(dialog) : GetOpenFileName(dialog);
                if (selected) return Marshal.PtrToStringUni(fileBuffer);
                int error = CommDlgExtendedError();
                if (error != 0)
                    throw new Win32Exception(error, $"The file dialog failed (code 0x{error:X}).");
                return null;
            }
            finally
            {
                Marshal.FreeHGlobal(fileBuffer);
            }
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileName([In, Out] OPENFILENAME lpofn);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetSaveFileName([In, Out] OPENFILENAME lpofn);

        [DllImport("comdlg32.dll")]
        private static extern int CommDlgExtendedError();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private sealed class OPENFILENAME
        {
            public OPENFILENAME()
            {
                lStructSize = Marshal.SizeOf<OPENFILENAME>();
                nMaxFile = FileBufferSize;
                lpstrFile = IntPtr.Zero;
                lpstrFileTitle = IntPtr.Zero;
                nMaxFileTitle = FileTitleBufferSize;
            }

            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string? lpstrFilter;
            public string? lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public string? lpstrInitialDir;
            public string? lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string? lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public string? lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        /// <summary>
        /// Populates a ComboBox with discovered app entries and pre-selects the saved path if present.
        /// If no path is set, nothing is selected — index 0 is never defaulted to, as that would
        /// silently write the first app in the list into the path even though the user never chose it.
        /// </summary>
        internal static void PopulateAppComboBox(
            ComboBox combo,
            IList<AppDiscovery.AppEntry> apps,
            string currentPath)
        {
            combo.Items.Clear();

            foreach (var app in apps)
                combo.Items.Add(new ComboBoxItem { Content = app.Name, Tag = app.Path });

            if (!string.IsNullOrWhiteSpace(currentPath))
            {
                // Try to find the saved path in the discovered apps list
                foreach (var item in combo.Items)
                {
                    if (item is ComboBoxItem cbi && cbi.Tag is string path && path == currentPath)
                    {
                        combo.SelectedItem = cbi;
                        return;
                    }
                }

                // currentPath was set but not found in the discovered list (e.g. custom/browsed path)
                // — insert it so the user can see what was previously selected
                var name = System.IO.Path.GetFileNameWithoutExtension(currentPath);
                var customItem = new ComboBoxItem { Content = $"{name} (custom)", Tag = currentPath };
                combo.Items.Insert(0, customItem);
                combo.SelectedItem = customItem;
            }

            // If no path is set, leave the combo with nothing selected.
            // Do NOT default to index 0 — that would silently write the first
            // app in the list into the path even though the user never chose it.
        }

        /// <summary>
        /// Sets the ComboBox selection to the given path, inserting a new item if not already present.
        /// </summary>
        internal static void SetComboBoxToCustomPath(ComboBox combo, string path)
        {
            foreach (var item in combo.Items)
            {
                if (item is ComboBoxItem cbi && cbi.Tag is string tag && tag == path)
                {
                    combo.SelectedItem = cbi;
                    return;
                }
            }

            var name = System.IO.Path.GetFileNameWithoutExtension(path);
            var newItem = new ComboBoxItem { Content = name, Tag = path };
            combo.Items.Insert(0, newItem);
            combo.SelectedItem = newItem;
        }
    }
}