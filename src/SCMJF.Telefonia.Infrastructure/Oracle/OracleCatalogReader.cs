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

    internal const string LocalitiesSql = """
        select cd_localidade, trim(ds_localidade), cd_setor
          from dbamv.localidade
         where cd_localidade is not null
           and ds_localidade is not null
           and cd_setor is not null
         order by cd_setor, ds_localidade, cd_localidade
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
            var localities = await ReadLocalitiesAsync(connection, cancellationToken)
                .ConfigureAwait(false);

            return new OracleCatalogSnapshot(registrations, sectors, localities);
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

    private static async Task<IReadOnlyList<OracleLocalityOption>> ReadLocalitiesAsync(
        OracleConnection connection,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.BindByName = true;
        command.CommandText = LocalitiesSql;
        command.CommandTimeout = CommandTimeoutSeconds;
        var values = new List<OracleLocalityOption>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            values.Add(new OracleLocalityOption(
                Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                Convert.ToString(reader.GetValue(1), CultureInfo.CurrentCulture)?.Trim() ?? string.Empty,
                Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture)));
        }

        return values
            .Where(value => !string.IsNullOrWhiteSpace(value.Description))
            .DistinctBy(value => value.Code)
            .ToList();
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
