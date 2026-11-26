using BHMS_Backend.Domain.Constants;
using BHMS_Backend.Domain.Properties;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace BHMS_Backend.Web.FunctionalTests.Architecture;

public sealed class ContractValueArchitectureTests
{
    [Test]
    public void ProductionConsumersShouldUseOwnedContractValues()
    {
        var root = FindSourceRoot();
        var failures = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path =>
                !path.EndsWith(".g.cs", StringComparison.Ordinal)
                && !path.EndsWith(".generated.cs", StringComparison.Ordinal)
                && !path.EndsWith(".Designer.cs", StringComparison.Ordinal)
            )
            .Where(path =>
                !Path.GetRelativePath(root, path)
                    .Split(Path.DirectorySeparatorChar)
                    .Any(part => part is "Migrations" or "obj" or "bin")
            )
            .SelectMany(path =>
                Inspect(File.ReadAllText(path))
                    .Select(failure => $"{Path.GetRelativePath(root, path)}:{failure}")
            )
            .ToArray();

        failures.ShouldBeEmpty();
    }

    [TestCase("ApplicationErrors.Validation(\"typo\", message);", false)]
    [TestCase("ApplicationErrors.Validation(message: message, field: \"typo\");", false)]
    [TestCase(
        "global::BHMS_Backend.Application.Common.Results.ApplicationErrors.NotFound(\"Room\", id);",
        false
    )]
    [TestCase("rule\n.OverridePropertyName(\"access.assignments\");", false)]
    [TestCase("new Dictionary<string, string[]> { [\"typo\"] = [message] };", false)]
    [TestCase("new Dictionary<string, string[]> { { \"typo\", new[] { message } } };", false)]
    [TestCase("RuleFor(x => x.Status).Must(value => value is \"actve\");", false)]
    [TestCase("var value = \"inactive\";", false)]
    [TestCase(
        "ApplicationErrors.Validation(UserAccountFields.Create.AccessAssignments, message);",
        true
    )]
    [TestCase("rule.OverridePropertyName(propertyName: \"typo\");", false)]
    [TestCase("rule.AccountText(maxLength: 200, field: \"typo\");", false)]
    [TestCase("rule.OverridePropertyName(string.Empty);", true)]
    [TestCase("// ApplicationErrors.Validation(\"typo\", message);", true)]
    [TestCase("var message = \"A Room starts available or inactive.\";", true)]
    [TestCase("var value = StatusValues.Inactive;", true)]
    [TestCase("Other(field: \"local\");", true)]
    [TestCase(
        "using Errors = BHMS_Backend.Application.Common.Results.ApplicationErrors; Errors.Validation(\"typo\", message);",
        false
    )]
    [TestCase("TypedResults.NotFound(\"payload\");", true)]
    public void GuardShouldRecognizeContractContexts(string source, bool accepted)
    {
        Inspect(source).Any().ShouldBe(!accepted);
    }

    [Test]
    public void CanonicalDefinitionsShouldBeAllowedOnlyInTheirOwner()
    {
        Inspect(
                "namespace BHMS_Backend.Domain.Constants; public static class StatusValues { public const string Active = \"active\"; }"
            )
            .ShouldBeEmpty();
        Inspect(
                "namespace Other; public static class StatusValues { public const string Active = \"active\"; }"
            )
            .ShouldNotBeEmpty();
    }

    private static IEnumerable<string> Inspect(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var aliases = root.DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Where(directive => directive.Alias is not null)
            .ToDictionary(
                directive => directive.Alias!.Name.Identifier.ValueText,
                directive => directive.Name!.ToString(),
                StringComparer.Ordinal
            );
        foreach (
            var literal in root.DescendantNodes()
                .OfType<LiteralExpressionSyntax>()
                .Where(node => node.IsKind(SyntaxKind.StringLiteralExpression))
        )
        {
            var value = literal.Token.ValueText;
            var owner = CanonicalOwner(value);
            if (owner is not null && !IsOwnerDeclaration(literal, owner))
            {
                yield return Failure(literal, $"Use {owner} for canonical value '{value}'.");
                continue;
            }

            var argument = literal.Parent as ArgumentSyntax;
            if (argument?.Parent?.Parent is InvocationExpressionSyntax invocation)
            {
                var name = invocation.Expression.ToString();
                foreach (var alias in aliases)
                {
                    if (name.StartsWith(alias.Key + ".", StringComparison.Ordinal))
                    {
                        name = alias.Value + name[alias.Key.Length..];
                        break;
                    }
                }
                var index = invocation.ArgumentList.Arguments.IndexOf(argument);
                var parameter = argument.NameColon?.Name.Identifier.ValueText;
                var fieldPosition = FieldArgumentPosition(name);
                var fieldArgument =
                    fieldPosition is not null
                    && (
                        parameter is "field" or "propertyName"
                        || parameter is null && index == fieldPosition
                    );
                var resourceArgument =
                    (parameter == "resource" || parameter is null && index == 0)
                    && (
                        name.EndsWith("ApplicationErrors.NotFound", StringComparison.Ordinal)
                        || name.EndsWith("AccessErrors.NotFound", StringComparison.Ordinal)
                    );
                if (fieldArgument || resourceArgument)
                {
                    yield return Failure(literal, "Use the owning field or resource catalog.");
                }
            }

            if (
                literal
                    .Ancestors()
                    .OfType<ObjectCreationExpressionSyntax>()
                    .Any(creation =>
                        creation
                            .Type.ToString()
                            .Replace(" ", "", StringComparison.Ordinal)
                            .EndsWith("Dictionary<string,string[]>", StringComparison.Ordinal)
                    )
                && (
                    literal.Parent is ArgumentSyntax { Parent: BracketedArgumentListSyntax }
                    || literal.Parent is InitializerExpressionSyntax initializer
                        && initializer.Expressions.FirstOrDefault() == literal
                )
            )
            {
                yield return Failure(literal, "Use an owned field-error key.");
            }

            if (
                value.Length > 0
                && literal
                    .Ancestors()
                    .OfType<InvocationExpressionSyntax>()
                    .Any(call =>
                        call.Expression
                            is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Must" }
                        && call.Expression.ToString().Contains("RuleFor", StringComparison.Ordinal)
                        && call.Expression.ToString().Contains(".Status", StringComparison.Ordinal)
                    )
            )
            {
                yield return Failure(literal, "Use the canonical status parser and module policy.");
            }
        }
    }

    private static int? FieldArgumentPosition(string name)
    {
        if (
            name.EndsWith(".OverridePropertyName", StringComparison.Ordinal)
            || name.EndsWith(".AccountText", StringComparison.Ordinal)
            || name.EndsWith(".RequiredPassword", StringComparison.Ordinal)
            || name.EndsWith("ApplicationErrors.Validation", StringComparison.Ordinal)
        )
        {
            return 0;
        }
        if (
            name.EndsWith("IdentityOutcomeTranslator.Translate", StringComparison.Ordinal)
            || name.EndsWith("AccessInputRules.Assignments", StringComparison.Ordinal)
            || name.EndsWith("AccessInputRules.Capabilities", StringComparison.Ordinal)
        )
        {
            return 1;
        }
        return null;
    }

    private static string? CanonicalOwner(string value) =>
        value switch
        {
            StatusValues.Active or StatusValues.Inactive => typeof(StatusValues).FullName,
            CurrencyCodes.Vnd => typeof(CurrencyCodes).FullName,
            RoomStatusValues.Available
            or RoomStatusValues.PendingMoveIn
            or RoomStatusValues.Occupied => typeof(RoomStatusValues).FullName,
            Roles.Owner or Roles.Manager or Roles.CashierAccountant => typeof(Roles).FullName,
            "ProtectedOwnerInvariant" or "Password" =>
                "BHMS_Backend.Infrastructure.Identity.IdentityErrorCodes",
            "set" or "unset" => "BHMS_Backend.Application.Common.Auditing.AuditValueFormats",
            "Created" or "Changed" => "BHMS_Backend.Application.Users.Auditing.UserAuditMarkers",
            "events" or "actors" => "BHMS_Backend.Application.Audit.AuditCursorPurposes",
            "live" or "ready" => "BHMS_Backend.Shared.HealthCheckTags",
            "Bearer" or "bearer" => "BHMS_Backend.Web.Infrastructure.OpenApi.OpenApiSecurityNames",
            _ => null,
        };

    private static bool IsOwnerDeclaration(SyntaxNode node, string owner)
    {
        var type = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        var ns = node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault();
        return $"{ns?.Name}.{type?.Identifier.ValueText}" == owner
            && node.Ancestors()
                .OfType<FieldDeclarationSyntax>()
                .Any(field => field.Modifiers.Any(SyntaxKind.ConstKeyword));
    }

    private static string Failure(SyntaxNode node, string message) =>
        $"{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1}: {message}";

    private static string FindSourceRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "BHMS_Backend.slnx")))
            {
                return directory.FullName;
            }
        }
        throw new InvalidOperationException(
            "Contract source guards require the repository checkout."
        );
    }
}
