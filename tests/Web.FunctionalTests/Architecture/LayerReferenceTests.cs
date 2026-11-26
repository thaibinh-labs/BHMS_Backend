using System.Reflection;
using BHMS_Backend.Application.Common.Results;
using BHMS_Backend.Domain.Common;
using BHMS_Backend.Infrastructure.Data;

namespace BHMS_Backend.Web.FunctionalTests.Architecture;

/// <summary>
/// The layers depend in one direction: Domain, then Application, then Infrastructure, then Web.
/// This project references all four, so it is where the direction can be checked.
/// </summary>
public sealed class LayerReferenceTests
{
    private const string Domain = "BHMS_Backend.Domain";
    private const string Application = "BHMS_Backend.Application";
    private const string Infrastructure = "BHMS_Backend.Infrastructure";
    private const string Web = "BHMS_Backend.Web";

    [TestCase(typeof(BaseEntity), new[] { Application, Infrastructure, Web })]
    [TestCase(typeof(ApplicationErrors), new[] { Infrastructure, Web })]
    [TestCase(typeof(ApplicationDbContext), new[] { Web })]
    public void LayerShouldNotReferenceAnOuterLayer(Type anchor, string[] outerLayers)
    {
        var references = anchor
            .Assembly.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .ToArray();

        references.Intersect(outerLayers).ShouldBeEmpty(anchor.Assembly.GetName().Name);
    }

    [Test]
    public void AnchorsShouldBeTheExpectedAssemblies()
    {
        Assembly[] assemblies =
        [
            typeof(BaseEntity).Assembly,
            typeof(ApplicationErrors).Assembly,
            typeof(ApplicationDbContext).Assembly,
            typeof(Program).Assembly,
        ];

        assemblies
            .Select(assembly => assembly.GetName().Name)
            .ShouldBe([Domain, Application, Infrastructure, Web]);
    }
}
