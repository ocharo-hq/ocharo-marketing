using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Npgsql;
using NpgsqlTypes;

namespace OcharoMarketing.Persistence.Access;

/// <summary>Keeps the Data Protection key ring in the database, so a restart still opens the session cookies.</summary>
/// <remarks>The key manager's interface is synchronous, so the calls block; the table is append-only.</remarks>
public sealed class PostgresXmlRepository(NpgsqlDataSource dataSource) : IXmlRepository
{
    /// <inheritdoc />
    public IReadOnlyCollection<XElement> GetAllElements()
    {
        using var command = dataSource.CreateCommand(
            $"SELECT xml FROM {MarketingSchema.Name}.data_protection_keys ORDER BY id");
        using var reader = command.ExecuteReader();
        var elements = new List<XElement>();
        while (reader.Read())
            elements.Add(XElement.Parse(reader.GetString(0)));
        return elements;
    }

    /// <inheritdoc />
    public void StoreElement(XElement element, string friendlyName)
    {
        ArgumentNullException.ThrowIfNull(element);
        using var command = dataSource.CreateCommand(
            $"INSERT INTO {MarketingSchema.Name}.data_protection_keys (friendly_name, xml) VALUES ($1, $2)");
        command.Parameters.Add(new NpgsqlParameter { Value = friendlyName, NpgsqlDbType = NpgsqlDbType.Text });
        command.Parameters.Add(new NpgsqlParameter
        {
            Value = element.ToString(SaveOptions.DisableFormatting),
            NpgsqlDbType = NpgsqlDbType.Text,
        });
        command.ExecuteNonQuery();
    }
}
