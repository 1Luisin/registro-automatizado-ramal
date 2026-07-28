namespace SCMJF.Telefonia.Core.Enums;

[Flags]
public enum TelephonyDataArea
{
    None = 0,
    Calls = 1 << 0,
    Devices = 1 << 1,
    Contacts = 1 << 2,
    RawEvents = 1 << 3,
    CommandAudits = 1 << 4,
    All = Calls | Devices | Contacts | RawEvents | CommandAudits
}
