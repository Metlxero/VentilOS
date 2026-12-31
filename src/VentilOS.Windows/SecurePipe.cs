using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;
using VentilOS.Core.Ipc;

namespace VentilOS.Windows;

/// <summary>Canal que solo pueden leer las personas con sesión en este equipo. Nadie desde la red.</summary>
[SupportedOSPlatform("windows")]
public static class SecurePipe
{
    public static NamedPipeServerStream Create()
    {
        var security = new PipeSecurity();
        void Rule(IdentityReference who, PipeAccessRights rights, AccessControlType type) =>
            security.AddAccessRule(new PipeAccessRule(who, rights, type));

        Rule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny);
        Rule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow);
        Rule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow);
        Rule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.Read, AccessControlType.Allow);

        return NamedPipeServerStreamAcl.Create(FeedProtocol.PipeName, PipeDirection.Out, FeedServer.MaximumClients,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, inBufferSize: 0, outBufferSize: 64 * 1024, security);
    }
}
