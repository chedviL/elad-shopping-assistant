using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Shopping.Infrastructure.Persistence;

/// <summary>
/// Physical names in PostgreSQL are snake_case: columns, primary keys (pk_), foreign keys (fk_),
/// indexes (ix_ / ux_ for unique). Names configured explicitly are kept. Tables and CHECK
/// constraints are always named explicitly in the configurations.
/// The temporary skeleton table keeps its Phase 1 names so its migration history is untouched.
/// </summary>
internal static class SnakeCaseNaming
{
    public static void Apply(ModelBuilder modelBuilder, Func<IMutableEntityType, bool> include)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes().Where(include))
        {
            var table = entity.GetTableName()!;

            foreach (var property in entity.GetProperties())
            {
                if (property.FindAnnotation(RelationalAnnotationNames.ColumnName) is null)
                    property.SetColumnName(ToSnake(property.Name));
            }

            entity.FindPrimaryKey()?.SetName($"pk_{table}");

            foreach (var fk in entity.GetForeignKeys())
            {
                if (fk.FindAnnotation(RelationalAnnotationNames.Name) is null)
                    fk.SetConstraintName($"fk_{table}_{Columns(fk.Properties)}");
            }

            foreach (var index in entity.GetIndexes())
            {
                if (index.FindAnnotation(RelationalAnnotationNames.Name) is null)
                    index.SetDatabaseName($"{(index.IsUnique ? "ux" : "ix")}_{table}_{Columns(index.Properties)}");
            }
        }
    }

    private static string Columns(IEnumerable<IMutableProperty> properties) =>
        string.Join("_", properties.Select(p => p.GetColumnName()));

    public static string ToSnake(string name)
    {
        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                if (i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]))) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
