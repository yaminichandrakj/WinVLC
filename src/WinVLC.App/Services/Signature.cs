using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace WinVLC.Services;

/// <summary>Asks Windows whether a file is unchanged since VideoLAN signed it.</summary>
internal static unsafe partial class Signature
{
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInfo { public uint Size; public char* Path; public nint Handle; public nint KnownSubject; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size; public nint Policy, Sip; public uint Ui, Revocation, Union; public FileInfo* File;
        public uint State; public nint StateData; public nint Url; public uint Flags, UiContext; public nint SignatureSettings;
    }

    [LibraryImport("wintrust.dll")] private static partial int WinVerifyTrust(nint window, Guid* action, TrustData* data);

    public static bool IsVideoLan(string path)
    {
        fixed (char* p = path)
        {
            var file = new FileInfo { Size = (uint)sizeof(FileInfo), Path = p };
            var data = new TrustData { Size = (uint)sizeof(TrustData), Ui = 2, Union = 1, File = &file };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            if (WinVerifyTrust(-1, &action, &data) != 0) return false;
        }
        try
        {
#pragma warning disable SYSLIB0057 // The replacement can't read a signed program's certificate.
            using var signer = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return signer.GetNameInfo(X509NameType.SimpleName, forIssuer: false) == "VideoLAN";
        }
        catch (CryptographicException) { return false; }
    }
}
