using System.Data;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace SCMJF.Telefonia.Infrastructure.Oracle;

public sealed class OracleServiceOrderWriter : IOracleServiceOrderWriter
{
    internal const string ExistingOrderSql = """
        select cd_os
          from dbamv.solicitacao_os
         where cd_os_integra = :integration_key
           and rownum = 1
        """;

    internal const string ValidateReferencesSql = """
        select trim(caller.cd_usuario),
               trim(caller.nm_usuario),
               setor.cd_multi_empresa,
               tipo.sn_bem_obrigatorio,
               trim(operator_user.cd_usuario)
          from dbasgu.usuarios caller
          cross join dbamv.setor setor
          cross join dbamv.tipo_os tipo
          cross join dbasgu.usuarios operator_user
         where upper(caller.cd_usuario) = upper(:registration_code)
           and caller.sn_ativo = 'S'
           and setor.cd_setor = :sector_code
           and setor.sn_ativo = 'S'
           and tipo.cd_tipo_os = :service_type_code
           and upper(operator_user.cd_usuario) = upper(:operator_user_code)
           and operator_user.sn_ativo = 'S'
        """;

    internal const string InsertSql = """
        insert into dbamv.solicitacao_os (
            cd_os,
            dt_pedido,
            ds_servico,
            ds_observacao,
            dt_execucao,
            nm_solicitante,
            tp_situacao,
            cd_setor,
            cd_multi_empresa,
            cd_tipo_os,
            nm_usuario,
            dt_ultima_atualizacao,
            cd_oficina,
            sn_ordem_servico_principal,
            cd_os_integra,
            dt_integra,
            sn_paciente,
            ds_ramal,
            tp_prioridade,
            sn_recebida,
            cd_responsavel,
            sn_etiqueta_impressa,
            sn_email_enviado,
            tp_classificacao,
            ds_servico_geral,
            cd_usuario_cadastro_os,
            dt_usuario_cadastro_os,
            cd_usuario_ultima_modificacao,
            dt_usuario_ultima_modificacao,
            cd_usuario_fecha_os,
            dt_usuario_fecha_os
        ) values (
            dbamv.seq_os.nextval,
            :requested_at,
            :service_summary,
            :observation,
            :completed_at,
            :requester_name,
            'C',
            :sector_code,
            :company_code,
            :service_type_code,
            :registration_code,
            :completed_at,
            :office_code,
            'S',
            :integration_key,
            :completed_at,
            'N',
            :remote_extension,
            'M',
            'N',
            :operator_user_code,
            'N',
            'N',
            'P',
            :performed_service,
            :operator_user_code,
            :completed_at,
            :operator_user_code,
            :completed_at,
            :operator_user_code,
            :completed_at
        )
        returning cd_os into :generated_service_order_id
        """;

    private const int CommandTimeoutSeconds = 12;

    public async Task<OracleServiceOrderWriteResult> WriteAsync(
        string dataSource,
        string userId,
        string password,
        OracleServiceOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        var builder = new OracleConnectionStringBuilder
        {
            DataSource = dataSource.Trim(),
            UserID = userId.Trim(),
            Password = password,
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = 4,
            ConnectionTimeout = 5,
            ValidateConnection = true,
            PersistSecurityInfo = false
        };

        await using var connection = new OracleConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);

        var existingId = await FindExistingOrderAsync(
            connection,
            transaction,
            request.IntegrationKey,
            cancellationToken).ConfigureAwait(false);
        if (existingId is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new OracleServiceOrderWriteResult(existingId.Value, true);
        }

        var references = await ReadReferencesAsync(
            connection,
            transaction,
            request,
            cancellationToken).ConfigureAwait(false);
        if (references is null)
        {
            throw new OracleServiceOrderValidationException(
                "Matrícula, operador, setor ou serviço não foi encontrado como ativo no Oracle.");
        }
        if (string.Equals(references.AssetRequired, "S", StringComparison.OrdinalIgnoreCase))
        {
            throw new OracleServiceOrderValidationException(
                "O serviço selecionado exige um bem/patrimônio, campo ainda não disponível neste formulário.");
        }

        var generatedId = await InsertAsync(
            connection,
            transaction,
            request,
            references,
            cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new OracleServiceOrderWriteResult(generatedId, false);
    }

    internal static string BuildObservation(OracleServiceOrderRequest request)
    {
        var lines = new List<string>
        {
            "RELATO:",
            request.Report.Trim(),
            string.Empty,
            $"ATENDIMENTO: {request.AttendanceType.Trim()}"
        };
        if (!string.IsNullOrWhiteSpace(request.IpOrCode))
        {
            lines.Add($"IP/CÓDIGO: {request.IpOrCode.Trim()}");
        }
        lines.Add("ORIGEM: SCMJF Telefonia");
        lines.Add($"CHAMADA: {request.Direction.Trim()}");
        lines.Add($"INÍCIO: {request.RequestedLocal:dd/MM/yyyy HH:mm:ss}");
        lines.Add($"TÉRMINO: {request.CompletedLocal:dd/MM/yyyy HH:mm:ss}");
        lines.Add($"DISPOSITIVO: {request.DeviceName.Trim()}");
        lines.Add($"CALL-ID LOCAL: {request.IntegrationKey}");
        return string.Join(Environment.NewLine, lines);
    }

    private static void ValidateRequest(OracleServiceOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.IntegrationKey) || request.IntegrationKey.Length > 50)
        {
            throw new OracleServiceOrderValidationException("A chave de integração Oracle é inválida.");
        }
        if (string.IsNullOrWhiteSpace(request.RegistrationCode) || request.RegistrationCode.Length > 30)
        {
            throw new OracleServiceOrderValidationException("A matrícula selecionada é inválida.");
        }
        if (request.SectorCode <= 0 || request.ServiceTypeCode <= 0 || request.OfficeCode <= 0)
        {
            throw new OracleServiceOrderValidationException("Setor, serviço ou oficina Oracle é inválido.");
        }
        if (string.IsNullOrWhiteSpace(request.OperatorUserCode) || request.OperatorUserCode.Length > 30)
        {
            throw new OracleServiceOrderValidationException("O usuário operador do Windows é inválido.");
        }
        if (string.IsNullOrWhiteSpace(request.Report) || string.IsNullOrWhiteSpace(request.PerformedService))
        {
            throw new OracleServiceOrderValidationException("Relato e serviço realizado são obrigatórios.");
        }
        if (request.PerformedService.Length > 3000)
        {
            throw new OracleServiceOrderValidationException("Serviço realizado excede 3.000 caracteres.");
        }
    }

    private static async Task<long?> FindExistingOrderAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        string integrationKey,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, ExistingOrderSql);
        command.Parameters.Add("integration_key", OracleDbType.Varchar2, 50).Value = integrationKey;
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull
            ? null
            : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static async Task<ValidatedReferences?> ReadReferencesAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, ValidateReferencesSql);
        command.Parameters.Add("registration_code", OracleDbType.Varchar2, 30).Value = request.RegistrationCode;
        command.Parameters.Add("sector_code", OracleDbType.Int32).Value = request.SectorCode;
        command.Parameters.Add("service_type_code", OracleDbType.Int32).Value = request.ServiceTypeCode;
        command.Parameters.Add("operator_user_code", OracleDbType.Varchar2, 30).Value = request.OperatorUserCode;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }
        return new ValidatedReferences(
            Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)?.Trim() ?? request.RegistrationCode,
            Convert.ToString(reader.GetValue(1), CultureInfo.CurrentCulture)?.Trim() ?? request.RegistrationCode,
            Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
            Convert.ToString(reader.GetValue(3), CultureInfo.InvariantCulture)?.Trim(),
            Convert.ToString(reader.GetValue(4), CultureInfo.InvariantCulture)?.Trim() ?? request.OperatorUserCode);
    }

    private static async Task<long> InsertAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        ValidatedReferences references,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, InsertSql);
        command.Parameters.Add("requested_at", OracleDbType.Date).Value = request.RequestedLocal;
        command.Parameters.Add("service_summary", OracleDbType.Varchar2, 250).Value = Truncate(request.Report.Trim(), 250);
        command.Parameters.Add("observation", OracleDbType.Long).Value = BuildObservation(request);
        command.Parameters.Add("completed_at", OracleDbType.Date).Value = request.CompletedLocal;
        command.Parameters.Add("requester_name", OracleDbType.Varchar2, 40).Value = Truncate(references.RequesterName, 40);
        command.Parameters.Add("sector_code", OracleDbType.Int32).Value = request.SectorCode;
        command.Parameters.Add("company_code", OracleDbType.Int32).Value = references.CompanyCode;
        command.Parameters.Add("service_type_code", OracleDbType.Int32).Value = request.ServiceTypeCode;
        command.Parameters.Add("registration_code", OracleDbType.Varchar2, 30).Value = references.RegistrationCode;
        command.Parameters.Add("office_code", OracleDbType.Int32).Value = request.OfficeCode;
        command.Parameters.Add("integration_key", OracleDbType.Varchar2, 50).Value = request.IntegrationKey;
        command.Parameters.Add("remote_extension", OracleDbType.Varchar2, 20).Value = Truncate(request.RemoteExtension.Trim(), 20);
        command.Parameters.Add("operator_user_code", OracleDbType.Varchar2, 30).Value = references.OperatorUserCode;
        command.Parameters.Add("performed_service", OracleDbType.Varchar2, 3000).Value = request.PerformedService.Trim();
        var output = command.Parameters.Add("generated_service_order_id", OracleDbType.Int64);
        output.Direction = ParameterDirection.Output;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return output.Value is OracleDecimal oracleDecimal
            ? oracleDecimal.ToInt64()
            : Convert.ToInt64(output.Value, CultureInfo.InvariantCulture);
    }

    private static OracleCommand CreateCommand(
        OracleConnection connection,
        OracleTransaction transaction,
        string sql)
    {
        var command = connection.CreateCommand();
        command.BindByName = true;
        command.Transaction = transaction;
        command.CommandText = sql;
        command.CommandTimeout = CommandTimeoutSeconds;
        return command;
    }

    private static string Truncate(string value, int maximumLength)
        => value.Length <= maximumLength ? value : value[..maximumLength];

    private sealed record ValidatedReferences(
        string RegistrationCode,
        string RequesterName,
        int CompanyCode,
        string? AssetRequired,
        string OperatorUserCode);
}
