using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Runtime.Versioning;
using VentilOS.Core.Ipc;

namespace VentilOS.Windows;

/// <summary>Canal para las personas con sesión en este equipo. Nadie desde la red. Solo admite las órdenes de <see cref="FeedProtocol"/>.</summary>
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
        Rule(new SecurityIdentifier(WellKnownSidType.InteractiveSid, null), PipeAccessRights.ReadWrite, AccessControlType.Allow);

        return NamedPipeServerStreamAcl.Create(FeedProtocol.PipeName, PipeDirection.InOut, FeedServer.MaximumClients,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, inBufferSize: 64 * 1024, outBufferSize: 64 * 1024, security);
    }
}
