using SCMJF.Telefonia.Core.Enums;

namespace SCMJF.Telefonia.Core.Utilities;

public static class PortugueseLabels
{
    public static string ToPortugueseLabel(this CallDirection direction) => direction switch
    {
        CallDirection.Incoming => "Recebida",
        CallDirection.Outgoing => "Efetuada",
        _ => "Desconhecida"
    };

    public static string ToPortugueseLabel(this CallStatus status) => status switch
    {
        CallStatus.Ringing => "Tocando",
        CallStatus.Dialing => "Discando",
        CallStatus.Answered => "Atendida",
        CallStatus.InProgress => "Em andamento",
        CallStatus.OnHold => "Em espera",
        CallStatus.Finished => "Finalizada",
        CallStatus.Missed => "Perdida",
        CallStatus.Rejected => "Rejeitada",
        CallStatus.CanceledByCaller => "Cancelada pelo chamador",
        CallStatus.CanceledLocally => "Cancelada localmente",
        CallStatus.RemoteBusy => "Destino ocupado",
        CallStatus.Forwarded => "Encaminhada",
        CallStatus.Transferred => "Transferida",
        CallStatus.TransferFailed => "Transferência falhou",
        CallStatus.Error => "Erro",
        _ => "Incompleta"
    };

    public static string ToPortugueseLabel(this YealinkCommandType commandType) => commandType switch
    {
        YealinkCommandType.Answer => "Atender",
        YealinkCommandType.Reject => "Rejeitar",
        YealinkCommandType.End => "Encerrar",
        YealinkCommandType.Speaker => "Viva-voz",
        YealinkCommandType.Confirm => "Confirmar",
        YealinkCommandType.Hold => "Pausar",
        YealinkCommandType.Resume => "Despausar",
        YealinkCommandType.DirectTransfer => "Transferência direta",
        _ => "Personalizado"
    };
}
