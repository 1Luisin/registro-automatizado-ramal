using System.Data;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace SCMJF.Telefonia.Infrastructure.Oracle;

public sealed class OracleServiceOrderWriter : IOracleServiceOrderWriter
{
    internal const string TelephoneServiceSummary = "ATENDIMENTO TELEFONICO";

    internal const string ExistingOrderSql = """
        select os.cd_os,
               item.cd_itsolicitacao_os
          from dbamv.solicitacao_os os
          join dbamv.itsolicitacao_os item on item.cd_os = os.cd_os
         where os.cd_tipo_os = 479
           and os.nm_usuario = :registration_code
           and os.cd_setor = :sector_code
           and os.cd_localidade = :locality_code
           and os.cd_oficina = :office_code
           and os.ds_servico_geral = :attendance_type
           and os.ds_ramal = :remote_extension
           and os.dt_pedido = :requested_at
           and os.dt_execucao = :completed_at
           and item.cd_servico = 1455
           and item.hr_inicio = :requested_at
           and item.hr_final = :completed_at
           and item.ds_servico = :performed_service
           and rownum = 1
        """;

    internal const string ValidateReferencesSql = """
        select trim(caller.cd_usuario),
               trim(caller.nm_usuario),
               setor.cd_multi_empresa,
               trim(operator_user.cd_usuario),
               funcionario.cd_func
          from dbasgu.usuarios caller
          cross join dbamv.setor setor
          cross join dbasgu.usuarios operator_user
          join dbamv.funcionario funcionario
            on upper(funcionario.cd_usuario) = upper(operator_user.cd_usuario)
           and funcionario.sn_ativo = 'S'
          cross join dbamv.manu_serv servico
          join dbamv.ofi_serv oficina_servico
            on oficina_servico.cd_servico = servico.cd_servico
          cross join dbamv.localidade localidade
         where upper(caller.cd_usuario) = upper(:registration_code)
           and caller.sn_ativo = 'S'
           and setor.cd_setor = :sector_code
           and setor.sn_ativo = 'S'
           and upper(operator_user.cd_usuario) = upper(:operator_user_code)
           and operator_user.sn_ativo = 'S'
           and servico.cd_servico = 1455
           and oficina_servico.cd_oficina = :office_code
           and localidade.cd_localidade = :locality_code
           and localidade.cd_setor = setor.cd_setor
           and rownum = 1
        """;

    internal const string InsertOrderSql = """
        insert into dbamv.solicitacao_os (
            cd_os, dt_pedido, ds_servico, ds_observacao, dt_execucao,
            nm_solicitante, tp_situacao, cd_setor, cd_multi_empresa,
            cd_tipo_os, nm_usuario, dt_ultima_atualizacao, cd_localidade, cd_oficina,
            sn_ordem_servico_principal, sn_paciente, ds_ramal, tp_prioridade,
            sn_recebida, cd_responsavel, sn_etiqueta_impressa, sn_email_enviado,
            tp_classificacao, ds_servico_geral, cd_usuario_cadastro_os,
            dt_usuario_cadastro_os, cd_usuario_ultima_modificacao,
            dt_usuario_ultima_modificacao, cd_usuario_fecha_os, dt_usuario_fecha_os
        ) values (
            dbamv.seq_os.nextval, :requested_at, 'ATENDIMENTO TELEFONICO',
            :report, :completed_at, :requester_name, 'C', :sector_code,
            :company_code, 479, :registration_code, :completed_at, :locality_code, :office_code,
            'S', 'N', :remote_extension, 'M', 'N', :operator_user_code, 'N',
            'N', 'P', :attendance_type, :operator_user_code, :completed_at,
            :operator_user_code, :completed_at, :operator_user_code, :completed_at
        )
        returning cd_os into :generated_service_order_id
        """;

    internal const string InsertServiceItemSql = """
        insert into dbamv.itsolicitacao_os (
            cd_itsolicitacao_os, hr_final, hr_inicio, vl_tempo_gasto,
            cd_os, cd_func, cd_servico, ds_servico, vl_tempo_gasto_min,
            sn_check_list
        ) values (
            dbamv.seq_itos.nextval, :completed_at, :requested_at, :spent_hours,
            :service_order_id, :employee_code, 1455, :performed_service,
            :spent_minutes, 'N'
        )
        returning cd_itsolicitacao_os into :generated_service_item_id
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

        var existing = await FindExistingOrderAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new OracleServiceOrderWriteResult(existing.ServiceOrderId, existing.ServiceItemId, true);
        }

        var references = await ReadReferencesAsync(connection, transaction, request, cancellationToken).ConfigureAwait(false);
        if (references is null)
        {
            throw new OracleServiceOrderValidationException(
                "Matrícula, operador, funcionário, setor, localidade ou serviço padrão não foi encontrado com o vínculo esperado no Oracle.");
        }

        var serviceOrderId = await InsertOrderAsync(connection, transaction, request, references, cancellationToken).ConfigureAwait(false);
        var serviceItemId = await InsertServiceItemAsync(
            connection, transaction, request, references, serviceOrderId, cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return new OracleServiceOrderWriteResult(serviceOrderId, serviceItemId, false);
    }

    internal static OracleSpentTime CalculateSpentTime(DateTime startedAt, DateTime completedAt)
    {
        var elapsed = completedAt - startedAt;
        if (elapsed < TimeSpan.Zero)
        {
            throw new OracleServiceOrderValidationException("O término da chamada não pode ser anterior ao início.");
        }

        var roundedMinutes = (int)Math.Round(elapsed.TotalMinutes, MidpointRounding.AwayFromZero);
        return new OracleSpentTime(roundedMinutes / 60, roundedMinutes % 60);
    }

    private static void ValidateRequest(OracleServiceOrderRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.RegistrationCode) || request.RegistrationCode.Length > 30)
        {
            throw new OracleServiceOrderValidationException("A matrícula selecionada é inválida.");
        }
        if (request.SectorCode <= 0 || request.LocalityCode <= 0 || request.OfficeCode <= 0)
        {
            throw new OracleServiceOrderValidationException("Setor, localidade ou oficina Oracle é inválido.");
        }
        if (string.IsNullOrWhiteSpace(request.OperatorUserCode) || request.OperatorUserCode.Length > 30)
        {
            throw new OracleServiceOrderValidationException("O usuário operador do Windows é inválido.");
        }
        if (string.IsNullOrWhiteSpace(request.Report) || string.IsNullOrWhiteSpace(request.PerformedService))
        {
            throw new OracleServiceOrderValidationException("Relato e serviço realizado são obrigatórios.");
        }
        if (request.PerformedService.Length > 2000)
        {
            throw new OracleServiceOrderValidationException("Serviço realizado excede 2.000 caracteres.");
        }
        if (string.IsNullOrWhiteSpace(request.AttendanceType))
        {
            throw new OracleServiceOrderValidationException("O tipo de atendimento é obrigatório.");
        }
        _ = CalculateSpentTime(request.RequestedLocal, request.CompletedLocal);
    }

    private static async Task<ExistingOrder?> FindExistingOrderAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, ExistingOrderSql);
        AddRequestSignatureParameters(command, request);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }
        return new ExistingOrder(
            Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture),
            Convert.ToInt64(reader.GetValue(1), CultureInfo.InvariantCulture));
    }

    private static async Task<ValidatedReferences?> ReadReferencesAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, ValidateReferencesSql);
        command.Parameters.Add("registration_code", OracleDbType.Varchar2, 30).Value = request.RegistrationCode.Trim();
        command.Parameters.Add("sector_code", OracleDbType.Int32).Value = request.SectorCode;
        command.Parameters.Add("locality_code", OracleDbType.Int32).Value = request.LocalityCode;
        command.Parameters.Add("operator_user_code", OracleDbType.Varchar2, 30).Value = request.OperatorUserCode.Trim();
        command.Parameters.Add("office_code", OracleDbType.Int32).Value = request.OfficeCode;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }
        return new ValidatedReferences(
            Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)?.Trim() ?? request.RegistrationCode,
            Convert.ToString(reader.GetValue(1), CultureInfo.CurrentCulture)?.Trim() ?? request.RegistrationCode,
            Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture),
            Convert.ToString(reader.GetValue(3), CultureInfo.InvariantCulture)?.Trim() ?? request.OperatorUserCode,
            Convert.ToInt32(reader.GetValue(4), CultureInfo.InvariantCulture));
    }

    private static async Task<long> InsertOrderAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        ValidatedReferences references,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, transaction, InsertOrderSql);
        command.Parameters.Add("requested_at", OracleDbType.Date).Value = request.RequestedLocal;
        command.Parameters.Add("report", OracleDbType.Long).Value = request.Report.Trim();
        command.Parameters.Add("completed_at", OracleDbType.Date).Value = request.CompletedLocal;
        command.Parameters.Add("requester_name", OracleDbType.Varchar2, 40).Value = Truncate(references.RequesterName, 40);
        command.Parameters.Add("sector_code", OracleDbType.Int32).Value = request.SectorCode;
        command.Parameters.Add("company_code", OracleDbType.Int32).Value = references.CompanyCode;
        command.Parameters.Add("registration_code", OracleDbType.Varchar2, 30).Value = references.RegistrationCode;
        command.Parameters.Add("locality_code", OracleDbType.Int32).Value = request.LocalityCode;
        command.Parameters.Add("office_code", OracleDbType.Int32).Value = request.OfficeCode;
        command.Parameters.Add("remote_extension", OracleDbType.Varchar2, 20).Value = Truncate(request.RemoteExtension.Trim(), 20);
        command.Parameters.Add("operator_user_code", OracleDbType.Varchar2, 30).Value = references.OperatorUserCode;
        command.Parameters.Add("attendance_type", OracleDbType.Varchar2, 4000).Value = request.AttendanceType.Trim();
        var output = command.Parameters.Add("generated_service_order_id", OracleDbType.Int64);
        output.Direction = ParameterDirection.Output;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return ReadInt64(output.Value);
    }

    private static async Task<long> InsertServiceItemAsync(
        OracleConnection connection,
        OracleTransaction transaction,
        OracleServiceOrderRequest request,
        ValidatedReferences references,
        long serviceOrderId,
        CancellationToken cancellationToken)
    {
        var spentTime = CalculateSpentTime(request.RequestedLocal, request.CompletedLocal);
        await using var command = CreateCommand(connection, transaction, InsertServiceItemSql);
        command.Parameters.Add("completed_at", OracleDbType.Date).Value = request.CompletedLocal;
        command.Parameters.Add("requested_at", OracleDbType.Date).Value = request.RequestedLocal;
        command.Parameters.Add("spent_hours", OracleDbType.Int32).Value = spentTime.Hours;
        command.Parameters.Add("service_order_id", OracleDbType.Int64).Value = serviceOrderId;
        command.Parameters.Add("employee_code", OracleDbType.Int32).Value = references.EmployeeCode;
        command.Parameters.Add("performed_service", OracleDbType.Varchar2, 2000).Value = request.PerformedService.Trim();
        command.Parameters.Add("spent_minutes", OracleDbType.Int32).Value = spentTime.Minutes;
        var output = command.Parameters.Add("generated_service_item_id", OracleDbType.Int64);
        output.Direction = ParameterDirection.Output;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return ReadInt64(output.Value);
    }

    private static void AddRequestSignatureParameters(OracleCommand command, OracleServiceOrderRequest request)
    {
        command.Parameters.Add("registration_code", OracleDbType.Varchar2, 30).Value = request.RegistrationCode.Trim();
        command.Parameters.Add("sector_code", OracleDbType.Int32).Value = request.SectorCode;
        command.Parameters.Add("locality_code", OracleDbType.Int32).Value = request.LocalityCode;
        command.Parameters.Add("office_code", OracleDbType.Int32).Value = request.OfficeCode;
        command.Parameters.Add("attendance_type", OracleDbType.Varchar2, 4000).Value = request.AttendanceType.Trim();
        command.Parameters.Add("remote_extension", OracleDbType.Varchar2, 20).Value = Truncate(request.RemoteExtension.Trim(), 20);
        command.Parameters.Add("requested_at", OracleDbType.Date).Value = request.RequestedLocal;
        command.Parameters.Add("completed_at", OracleDbType.Date).Value = request.CompletedLocal;
        command.Parameters.Add("performed_service", OracleDbType.Varchar2, 2000).Value = request.PerformedService.Trim();
    }

    private static OracleCommand CreateCommand(OracleConnection connection, OracleTransaction transaction, string sql)
    {
        var command = connection.CreateCommand();
        command.BindByName = true;
        command.Transaction = transaction;
        command.CommandText = sql;
        command.CommandTimeout = CommandTimeoutSeconds;
        return command;
    }

    private static long ReadInt64(object value)
        => value is OracleDecimal oracleDecimal
            ? oracleDecimal.ToInt64()
            : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static string Truncate(string value, int maximumLength)
        => value.Length <= maximumLength ? value : value[..maximumLength];

    private sealed record ExistingOrder(long ServiceOrderId, long ServiceItemId);

    private sealed record ValidatedReferences(
        string RegistrationCode,
        string RequesterName,
        int CompanyCode,
        string OperatorUserCode,
        int EmployeeCode);
}

internal readonly record struct OracleSpentTime(int Hours, int Minutes);
