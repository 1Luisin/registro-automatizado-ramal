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
        select trim(to_char(cd_tipo_os)), trim(ds_tipo_os)
          from dbamv.tipo_os
         where cd_tipo_os is not null
           and ds_tipo_os is not null
           and upper(trim(ds_tipo_os)) like 'TI -%'
         order by ds_tipo_os, cd_tipo_os
        """;

    private const int CommandTimeoutSeconds = 8;

    public async Task<OracleCatalogSnapshot> ReadAsync(
        string dataSource,
        string userId,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSource);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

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
            var services = await ReadOptionsAsync(connection, ServicesSql, cancellationToken)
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

    private static async Task<IReadOnlyList<string>> ReadOptionsAsync(
        OracleConnection connection,
        string sql,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.BindByName = true;
        command.CommandText = sql;
        command.CommandTimeout = CommandTimeoutSeconds;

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
