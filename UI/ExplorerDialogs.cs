using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BfskaCreator.UI
{
    // Use the Windows Common Item Dialog, not the legacy shell folder tree.
    internal static class ExplorerDialogs
    {
        const uint FolderOptions=0x20|0x40|0x800|0x8;
        public static string PickFolder(IWin32Window owner,string initialPath)
        {
            var dialog=(IFileDialog)new FileOpenDialog();
            IShellItem folder=null,result=null;
            try{
                dialog.GetOptions(out uint options);
                dialog.SetOptions(options|FolderOptions);
                dialog.SetTitle("Choose BFSKA export directory");
                dialog.SetOkButtonLabel("Select Folder");
                if(Directory.Exists(initialPath)){
                    Guid iid=typeof(IShellItem).GUID;
                    if(SHCreateItemFromParsingName(Path.GetFullPath(initialPath),IntPtr.Zero,ref iid,out folder)==0)
                        dialog.SetFolder(folder);
                }
                int hr=dialog.Show(owner.Handle);
                if(hr==unchecked((int)0x800704C7))return null;
                Marshal.ThrowExceptionForHR(hr);
                dialog.GetResult(out result);
                result.GetDisplayName(0x80058000,out IntPtr name);
                try{return Marshal.PtrToStringUni(name);}finally{Marshal.FreeCoTaskMem(name);}
            }finally{
                if(result!=null)Marshal.FinalReleaseComObject(result);
                if(folder!=null)Marshal.FinalReleaseComObject(folder);
                Marshal.FinalReleaseComObject(dialog);
            }
        }
        internal static void ValidateFolderDialog()
        {
            var dialog=(IFileDialog)new FileOpenDialog();
            try{dialog.GetOptions(out uint options);dialog.SetOptions(options|FolderOptions);dialog.GetOptions(out options);
                if((options&FolderOptions)!=FolderOptions)throw new InvalidOperationException("Folder dialog flags were not applied.");
            }finally{Marshal.FinalReleaseComObject(dialog);}
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]
        static extern int SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItem item);
        [ComImport,Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class FileOpenDialog { }
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr context,ref Guid handler,ref Guid iid,out IntPtr value);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint type,out IntPtr name);
            void GetAttributes(uint mask,out uint attributes);
            void Compare(IShellItem other,uint hint,out int order);
        }
        [ComImport,Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count,IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events,out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem selection);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetResult(out IShellItem result);
            void AddPlace(IShellItem item,uint alignment);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int result);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
        }
    }
}
