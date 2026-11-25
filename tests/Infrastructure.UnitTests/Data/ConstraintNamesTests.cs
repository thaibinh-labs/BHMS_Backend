using System.Reflection;
using BHMS_Backend.Application.Common.Interfaces;
using BHMS_Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Infrastructure.UnitTests.Data;

public sealed class ConstraintNamesTests
{
    // Every module keeps its own *ConstraintNames class; the test finds them all, so a new module
    // is covered without touching this file.
    private static IReadOnlyList<(string Owner, string Name, string Value)> Declared() =>
        typeof(IApplicationDbContext)
            .Assembly.GetTypes()
            .Where(type =>
                type.IsAbstract && type.IsSealed && type.Name.EndsWith("ConstraintNames")
            )
            .SelectMany(type =>
                type.GetFields(BindingFlags.Public | BindingFlags.Static)
                    .Where(field => field.IsLiteral && field.FieldType == typeof(string))
                    .Select(field => (type.Name, field.Name, (string)field.GetRawConstantValue()!))
            )
            .ToList();

    [Test]
    public void EveryModuleShouldDeclareItsConstraintNames() =>
        Declared().Select(item => item.Owner).Distinct().Count().ShouldBeGreaterThanOrEqualTo(4);

    [Test]
    public void NoTwoConstraintNamesShouldShareAValue() =>
        Declared()
            .GroupBy(item => item.Value)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ShouldBeEmpty();

    [Test]
    public void EveryDeclaredNameShouldBeAUniqueIndexOfTheModel()
    {
        // No connection is opened: building the model needs none.
        using var context = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql("Host=unused").Options
        );
        var uniqueIndexes = context
            .Model.GetEntityTypes()
            .SelectMany(entity => entity.GetDeclaredIndexes())
            .Where(index => index.IsUnique)
            .Select(index => index.GetDatabaseName())
            .ToHashSet(StringComparer.Ordinal);

        Declared()
            .Where(item => !uniqueIndexes.Contains(item.Value))
            .Select(item => $"{item.Owner}.{item.Name} = {item.Value}")
            .ShouldBeEmpty();
    }
}
