using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ProcureFlow.DataAccess.Configurations;

internal static class ConfigurationExtensions
{
    public const string NotDeletedFilter = "[IsDeleted] = 0";

    public static PropertyBuilder<decimal> HasMoneyPrecision(this PropertyBuilder<decimal> builder)
        => builder.HasPrecision(18, 2);

    public static PropertyBuilder<decimal> HasQuantityPrecision(this PropertyBuilder<decimal> builder)
        => builder.HasPrecision(18, 3);

    public static PropertyBuilder<decimal> HasRatePrecision(this PropertyBuilder<decimal> builder)
        => builder.HasPrecision(5, 2);
}
