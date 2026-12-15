using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace ZomboidManager;

/// <summary>
/// Checks that a downloaded steamcmd.exe carries a valid Authenticode signature from Valve.
/// </summary>
public static class SteamCmdSignature
{
    /// <summary>
    /// Valve's signer names, matched exactly against the certificate's O or CN.
    /// The stub in steamcmd.zip is signed as "Valve"; the self-updated client as "Valve Corp.".
    /// </summary>
    public static IReadOnlyList<string> ExpectedPublishers { get; } = new[] { "Valve", "Valve Corp." };

    private const string CommonNameOid = "2.5.4.3";
    private const string OrganizationOid = "2.5.4.10";

    /// <summary>Returns null when the file is trusted, otherwise the reason it was rejected.</summary>
    public static string? Verify(string filePath)
    {
        int status;
        try
        {
            status = WinTrust.VerifyEmbeddedSignature(filePath);
        }
        catch (Exception ex)
        {
            return "The SteamCMD signature could not be checked: " + ex.Message;
        }

        if (status != 0)
            return $"steamcmd.exe does not have a valid digital signature (0x{status:X8}).";

        X500DistinguishedName? subject;
        try
        {
#pragma warning disable SYSLIB0057 // Reads the signer of an Authenticode-signed file; X509CertificateLoader has no equivalent.
            using X509Certificate signer = X509Certificate.CreateFromSignedFile(filePath);
#pragma warning restore SYSLIB0057
            using var certificate = new X509Certificate2(signer);
            subject = certificate.SubjectName;
        }
        catch (Exception ex)
        {
            return "The SteamCMD signer could not be read: " + ex.Message;
        }

        return IsExpectedPublisher(subject)
            ? null
            : "steamcmd.exe is not signed by Valve.";
    }

    public static bool IsExpectedPublisher(X500DistinguishedName? subject)
    {
        if (subject is null)
            return false;

        foreach (X500RelativeDistinguishedName name in subject.EnumerateRelativeDistinguishedNames())
        {
            if (name.HasMultipleElements)
                continue;

            string? oid = name.GetSingleElementType().Value;
            if (oid is not (OrganizationOid or CommonNameOid))
                continue;

            string? value = name.GetSingleElementValue();
            if (ExpectedPublishers.Contains(value, StringComparer.Ordinal))
                return true;
        }

        return false;
    }

    private static class WinTrust
    {
        private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

        private const uint UiNone = 2;
        private const uint RevokeNone = 0;
        private const uint ChoiceFile = 1;
        private const uint StateActionVerify = 1;
        private const uint StateActionClose = 2;
        private const uint RevocationCheckNone = 0x00000010;

        public static int VerifyEmbeddedSignature(string filePath)
        {
            IntPtr pathPointer = Marshal.StringToCoTaskMemUni(filePath);
            IntPtr fileInfoPointer = Marshal.AllocHGlobal(Marshal.SizeOf<TrustFileInfo>());
            try
            {
                var fileInfo = new TrustFileInfo
                {
                    StructSize = (uint)Marshal.SizeOf<TrustFileInfo>(),
                    FilePath = pathPointer
                };
                Marshal.StructureToPtr(fileInfo, fileInfoPointer, fDeleteOld: false);

                var data = new TrustData
                {
                    StructSize = (uint)Marshal.SizeOf<TrustData>(),
                    UiChoice = UiNone,
                    RevocationChecks = RevokeNone,
                    UnionChoice = ChoiceFile,
                    File = fileInfoPointer,
                    StateAction = StateActionVerify,
                    ProviderFlags = RevocationCheckNone
                };

                Guid action = GenericVerifyV2;
                int result = WinVerifyTrust(IntPtr.Zero, ref action, ref data);

                data.StateAction = StateActionClose;
                WinVerifyTrust(IntPtr.Zero, ref action, ref data);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(fileInfoPointer);
                Marshal.FreeCoTaskMem(pathPointer);
            }
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid actionId, ref TrustData data);

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustFileInfo
        {
            public uint StructSize;
            public IntPtr FilePath;
            public IntPtr FileHandle;
            public IntPtr KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData
        {
            public uint StructSize;
            public IntPtr PolicyCallbackData;
            public IntPtr SipClientData;
            public uint UiChoice;
            public uint RevocationChecks;
            public uint UnionChoice;
            public IntPtr File;
            public uint StateAction;
            public IntPtr StateData;
            public IntPtr UrlReference;
            public uint ProviderFlags;
            public uint UiContext;
            public IntPtr SignatureSettings;
        }
    }
}
