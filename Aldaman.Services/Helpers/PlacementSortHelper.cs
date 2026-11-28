using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Resources;
using Aldaman.Persistence.Entities;
using Aldaman.Persistence.Enums;
using Aldaman.Services.Constants;
using Aldaman.Services.Resources;
using Microsoft.EntityFrameworkCore;

namespace Aldaman.Services.Helpers;

/// <summary>
/// Helper for generating and caching database-level sorting expressions for PlaceToShowEnum across entities.
/// </summary>
public static class PlacementSortHelper
{
    /// <summary>
    /// Thread-safe cache storing pre-built sorting expressions keyed by normalized culture code.
    /// </summary>
    private static readonly ConcurrentDictionary<string, Expression<Func<ContentGroupEntity, string>>> ContentGroupPlacementSortCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Cached <see cref="MethodInfo"/> for <c>EF.Functions.Collate</c>, used when dynamically building expression call nodes.
    /// The empty strings <c>("", "")</c> are compile-time dummy arguments required to resolve the method overload in the expression tree and are never evaluated at runtime.
    /// </summary>
    private static readonly MethodInfo CollateMethod = ((MethodCallExpression)((Expression<Func<string>>)(() => EF.Functions.Collate("", ""))).Body).Method;

    private static readonly (PlaceToShowEnum Flag, string ResourceKey)[] FlagDefinitions =
    [
        (PlaceToShowEnum.HomePage, UIResources.HomePage),
        (PlaceToShowEnum.TopNavigation, UIResources.TopNavigation),
        (PlaceToShowEnum.Footer, UIResources.Footer),
        (PlaceToShowEnum.Sidebar, UIResources.Sidebar)
    ];

    private const int TotalCombinations = 16; // 2^4 combinations for PlaceToShowEnum flags

    /// <summary>
    /// Returns a cached LINQ expression that maps <see cref="PlaceToShowEnum"/> flags to localized display text
    /// via a SQL CASE statement, enabling culture-aware alphabetical sorting directly in the database.
    /// </summary>
    /// <param name="culture">Target culture code for localized labels and SQL collation (e.g. "cs", "en").</param>
    /// <returns>A collated string expression for EF Core OrderBy queries.</returns>
    public static Expression<Func<ContentGroupEntity, string>> GetOrCreatePlacementSortExpression(string? culture)
    {
        string normalizedCulture = CultureHelper.NormalizeCulture(culture);

        return ContentGroupPlacementSortCache.GetOrAdd(normalizedCulture, static cult =>
        {
            string[] labelsByValue = BuildLocalizedLabels(cult);
            string collation = MsSqlCollationConstants.GetCollationForCulture(cult);

            ParameterExpression parameter = Expression.Parameter(typeof(ContentGroupEntity), "p");
            MemberExpression property = Expression.Property(parameter, nameof(ContentGroupEntity.PlaceToShow));

            // Default fallback is None / NotSet (index 0)
            Expression body = Expression.Constant(labelsByValue[0]);

            // Build nested conditional expressions: p.PlaceToShow == Flag ? Label : ElseBody
            for (int i = TotalCombinations - 1; i >= 1; i--)
            {
                BinaryExpression matchesPlacementValue = Expression.Equal(
                    property,
                    Expression.Constant((PlaceToShowEnum)i, typeof(PlaceToShowEnum)));

                body = Expression.Condition(matchesPlacementValue, Expression.Constant(labelsByValue[i]), body);
            }

            // Wrap with EF.Functions.Collate(body, collation)
            MethodCallExpression collateCall = Expression.Call(
                null,
                CollateMethod,
                Expression.Property(null, typeof(EF), nameof(EF.Functions)),
                body,
                Expression.Constant(collation));

            return Expression.Lambda<Func<ContentGroupEntity, string>>(collateCall, parameter);
        });
    }

    /// <summary>
    /// Generates an array of localized display strings for all 16 possible <see cref="PlaceToShowEnum"/> flag combinations,
    /// indexed by their integer value (0 to 15).
    /// </summary>
    private static string[] BuildLocalizedLabels(string normalizedCulture)
    {
        CultureInfo cultureInfo = CultureInfo.GetCultureInfo(normalizedCulture);
        ResourceManager resourceManager = new(typeof(UIResources));

        string notSet = GetResourceString(resourceManager, UIResources.NotSet, cultureInfo);

        (PlaceToShowEnum Flag, string Label)[] localizedFlags = new (PlaceToShowEnum, string)[FlagDefinitions.Length];
        for (int i = 0; i < FlagDefinitions.Length; i++)
        {
            localizedFlags[i] = (FlagDefinitions[i].Flag, GetResourceString(resourceManager, FlagDefinitions[i].ResourceKey, cultureInfo));
        }

        string[] labelsByValue = new string[TotalCombinations];
        labelsByValue[0] = notSet;

        List<string> parts = new(FlagDefinitions.Length);
        for (int i = 1; i < TotalCombinations; i++)
        {
            PlaceToShowEnum enumValue = (PlaceToShowEnum)i;
            parts.Clear();

            foreach (var (flag, label) in localizedFlags)
            {
                if ((enumValue & flag) == flag)
                {
                    parts.Add(label);
                }
            }

            labelsByValue[i] = string.Join(", ", parts);
        }

        return labelsByValue;
    }

    private static string GetResourceString(ResourceManager resourceManager, string resourceKey, CultureInfo cultureInfo)
    {
        return resourceManager.GetString(resourceKey, cultureInfo) ?? resourceKey;
    }
}
