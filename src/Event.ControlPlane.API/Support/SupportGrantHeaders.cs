// ABOUTME: Defines the bounded support-access request header shared by supported operator reads.
// ABOUTME: Keeps the transport name stable after retiring the support endpoint extension module.

namespace Event.ControlPlane.API.Support;

public static class SupportGrantHeaders
{
    public const string HeaderName = "X-Support-Grant-ID";
}
