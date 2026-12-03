using SCMJF.Telefonia.App.Services;
using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.App.Tests;

internal static class TestModels
{
    public static ActiveCallItem ActiveCall(
        bool canAnswer = true,
        bool canReject = true,
        bool canEnd = false,
        string status = "Tocando",
        bool canHold = false,
        bool canResume = false,
        CallDirection directionKind = CallDirection.Incoming)
        => new(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Recepção",
            "Recebida",
            "Maria",
            "2199",
            "2100",
            status,
            DateTime.Now.AddSeconds(-3),
            canAnswer,
            canReject,
            canEnd,
            canHold,
            canResume,
            directionKind);

    public static DeviceItem Device(bool hasCredential = true)
        => new(
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            "Recepção",
            "805E0C22913E",
            "172.18.93.168",
            "2100",
            "T23G",
            "44.84.0.125",
            "Registrado",
            DateTime.Now,
            true,
            true,
            hasCredential,
            "172.18.93.168",
            "ANSWER",
            "CANCEL",
            "CALLEND",
            "SPEAKER",
            "OK",
            "F_HOLD",
            "F2");
}
