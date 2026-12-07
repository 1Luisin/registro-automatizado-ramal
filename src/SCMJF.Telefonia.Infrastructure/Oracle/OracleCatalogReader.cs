using System.Globalization;
using Oracle.ManagedDataAccess.Client;

namespace SCMJF.Telefonia.Infrastructure.Oracle;

public sealed class OracleCatalogReader : IOracleCatalogReader
{
    internal const string RegistrationsSql = """
        select trim(cd_usuario), trim(nm_usuario)
          from dbasgu.usuarios
         where sn_ativo = 'S'
           and cd_usuario is not null
           and nm_usuario is not null
         order by nm_usuario, cd_usuario
        """;

    internal const string SectorsSql = """
        select trim(to_char(cd_setor)), trim(nm_setor)
          from dbamv.setor
         where sn_ativo = 'S'
           and cd_setor is not null
           and nm_setor is not null
         order by nm_setor, cd_setor
        """;

    internal const string ServicesSql = """
        select distinct trim(to_char(servico.cd_servico)), trim(servico.nm_servico)
          from dbamv.manu_serv servico
          join dbamv.ofi_serv oficina_servico
            on oficina_servico.cd_servico = servico.cd_servico
         where oficina_servico.cd_oficina = :office_code
           and servico.cd_servico is not null
           and servico.nm_servico is not null
           and upper(trim(servico.nm_servico)) like 'TI -%'
         order by trim(servico.nm_servico), trim(to_char(servico.cd_servico))
        """;

    private const int CommandTimeoutSeconds = 8;

    public async Task<OracleCatalogSnapshot> ReadAsync(
        string dataSource,
        string userId,
        string password,
        int officeCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(officeCode);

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

        try
        {
            await ExecuteNonQueryAsync(connection, "set transaction read only", cancellationToken)
                .ConfigureAwait(false);

            var registrations = await ReadOptionsAsync(connection, RegistrationsSql, cancellationToken)
                .ConfigureAwait(false);
            var sectors = await ReadOptionsAsync(connection, SectorsSql, cancellationToken)
                .ConfigureAwait(false);
            var services = await ReadServicesAsync(connection, officeCode, cancellationToken)
                .ConfigureAwait(false);

            return new OracleCatalogSnapshot(registrations, sectors, services);
        }
        finally
        {
            try
            {
                await ExecuteNonQueryAsync(connection, "rollback", CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (OracleException)
            {
                // Fechar a conexão também desfaz a transação somente leitura.
            }
        }
    }

    private static async Task<IReadOnlyList<string>> ReadServicesAsync(
        OracleConnection connection,
        int officeCode,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.BindByName = true;
        command.CommandText = ServicesSql;
        command.CommandTimeout = CommandTimeoutSeconds;
        command.Parameters.Add("office_code", OracleDbType.Int32).Value = officeCode;
        return await ReadOptionsAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<string>> ReadOptionsAsync(
        OracleConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.BindByName = true;
        command.CommandText = sql;
        command.CommandTimeout = CommandTimeoutSeconds;

        return await ReadOptionsAsync(command, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<string>> ReadOptionsAsync(
        OracleCommand command,
        CancellationToken cancellationToken)
    {

        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var code = Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)?.Trim();
            var description = Convert.ToString(reader.GetValue(1), CultureInfo.CurrentCulture)?.Trim();
            if (!string.IsNullOrWhiteSpace(code) && !string.IsNullOrWhiteSpace(description))
            {
                values.Add($"{code} - {description}");
            }
        }

        return values
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static async Task ExecuteNonQueryAsync(
        OracleConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = CommandTimeoutSeconds;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
