namespace Erp.Modules.Core.Enums;

public enum DeviceStatus
{
    Active,
    Revoked
}

// A workstation key is sent with a staff sign-in; a queue display key reads only the waiting-room feed of its branch and
// never signs anyone in.
public enum DeviceKind
{
    Workstation,
    QueueDisplay
}

public enum BranchSource
{
    RegisteredDevice,
    UserSelected,
    None
}

public enum SessionEndReason
{
    SignOut,
    BranchSwitched,
    RemoteSignOut,
    DeviceRevoked,
    UserRevoked,
    Expired
}

public enum NotificationChannel
{
    InApp,
    Push,
    Sms,
    Email,
    WhatsApp
}

public enum DeliveryStatus
{
    Queued,
    Sending,
    Sent,
    Failed,
    Skipped
}

public enum PushPlatform
{
    Android,
    iOS,
    Web
}
