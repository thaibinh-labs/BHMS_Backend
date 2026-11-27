using BHMS_Backend.Application.Common.Auditing;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Application.UnitTests.Audit;

public sealed class AuditEntityTests
{
    private const string Create = "sample.create";
    private const string Update = "sample.update";
    private const string Rename = "sample.rename";

    private static readonly AuditField<string?> s_code = AuditField.Text(
        "Code",
        AuditVisibilityRequirement.AuditReader
    );

    private static readonly AuditField<string?> s_name = AuditField.Text(
        "Name",
        AuditVisibilityRequirement.AuditReader
    );

    private static readonly AuditField<string?> s_note = AuditField.Presence(
        "Note",
        AuditVisibilityRequirement.AuditReader
    );

    private static readonly AuditField<bool?> s_hasDocument = AuditField.Boolean(
        "HasDocument",
        AuditVisibilityRequirement.AuditReader
    );

    private static readonly AuditField<string?> s_changed = AuditField.NameList(
        "ChangedFields",
        AuditVisibilityRequirement.AuditReader,
        ["Phone", "Document"]
    );

    private static readonly AuditEntity<Sample> s_map = AuditEntity
        .For<Sample>("Sample", sample => sample.Id)
        .Field(s_code, sample => sample.Code)
        .Field(s_name, sample => sample.Name)
        .Field(s_note, sample => sample.Note)
        .Field(s_hasDocument, sample => sample.Document is not null)
        .Names(
            s_changed,
            ("Phone", sample => sample.Phone),
            (
                "Document",
                sample => sample.Document is { } document ? (document.Number, document.Place) : null
            )
        );

    private AuditCatalog _catalog = null!;
    private AuditScope _scope = null!;

    [SetUp]
    public void SetUp()
    {
        _catalog = new([new SampleDefinitions(s_map)], AuditVisibilityRequirement.Owner);
        _scope = new(_catalog);
    }

    [Test]
    public void AnAddedEntityShouldRecordEveryListedValueFromNull()
    {
        var sample = new Sample { Code = "S-1", Document = new("123", "HN") };
        _scope.Track(sample, added: true);

        Captured(Create, sample)
            .ShouldBe([new("Code", null, "S-1"), new("HasDocument", null, "True")]);
        _scope.Changed(sample).Count.ShouldBe(6);
    }

    [Test]
    public void ALoadedEntityShouldRecordOnlyChangedValuesWithMarkersAndNames()
    {
        var sample = new Sample
        {
            Code = "S-1",
            Name = "Old",
            Note = "private",
            Phone = "1",
            Document = new("123", "HN"),
        };
        _scope.Track(sample, added: false);
        Captured(Update, sample).ShouldBeEmpty();

        sample.Name = "New";
        sample.Note = "still private";
        sample.Phone = "2";
        // A new instance with the same values is not a change.
        sample.Document = new("123", "HN");

        Captured(Update, sample)
            .ShouldBe([
                new("Name", "Old", "New"),
                new("Note", "set", "set"),
                new("ChangedFields", null, "Phone"),
            ]);
        Captured(Rename, sample).ShouldBe([new("Name", "Old", "New")]);
        _scope.Changed(sample).ShouldBe(["Name", "Note", "Phone"]);
    }

    [Test]
    public void TheFirstSnapshotShouldWinUntilASuccessRebasesIt()
    {
        var sample = new Sample { Name = "Old" };
        _scope.Track(sample, added: false);
        sample.Name = "New";
        _scope.Track(sample, added: false);
        Captured(Rename, sample).ShouldBe([new("Name", "Old", "New")]);

        _scope.Rebase();
        Captured(Rename, sample).ShouldBeEmpty();
    }

    [Test]
    public void AnotherInstanceWithTheSameIdShouldReplaceADetachedSnapshot()
    {
        var added = new Sample { Name = "Old" };
        _scope.Track(added, added: true);
        var reloaded = new Sample(added.Id) { Name = "Old" };
        _scope.Track(reloaded, added: false);
        reloaded.Name = "New";

        Captured(Rename, reloaded).ShouldBe([new("Name", "Old", "New")]);
    }

    [Test]
    public void RecaptureShouldTakeOwnedValuesThatArriveAfterTheOwner()
    {
        var sample = new Sample { Phone = "1" };
        _scope.Track(sample, added: false);
        sample.Document = new("123", "HN");
        _scope.Recapture(typeof(Sample), sample.Id);

        _scope.Changed(sample).ShouldBeEmpty();
    }

    [Test]
    public void ForgetShouldDropSnapshotsAndUnmappedEntitiesShouldBeIgnored()
    {
        var sample = new Sample();
        _scope.Track(sample, added: false);
        _scope.Track(new object(), added: false);
        _scope.Forget();

        Captured(Update, sample).ShouldBeEmpty();
        Should.Throw<InvalidOperationException>(() => _scope.Changed(sample));
    }

    [Test]
    public void TheCatalogShouldRejectAMappedFieldNoOperationRecords()
    {
        var unlisted = AuditEntity
            .For<Sample>("Sample", sample => sample.Id)
            .Field(
                AuditField.Text("Secret", AuditVisibilityRequirement.Owner),
                sample => sample.Name
            );

        Should.Throw<ArgumentException>(() =>
            new AuditCatalog([new SampleDefinitions(unlisted)], AuditVisibilityRequirement.Owner)
        );
    }

    private AuditFieldChange[] Captured(string action, Sample sample) =>
        _scope.Captured(_catalog.Find(action, "Sample")!, sample.Id).ToArray();

    private sealed record Document(string Number, string Place);

    private sealed class Sample(Guid? id = null)
    {
        public Guid Id { get; } = id ?? Guid.NewGuid();

        public string? Code { get; set; }

        public string? Name { get; set; }

        public string? Note { get; set; }

        public string? Phone { get; set; }

        public Document? Document { get; set; }
    }

    private sealed class SampleDefinitions(AuditEntity map) : IAuditDefinitionProvider
    {
        public IEnumerable<AuditOperationDefinition> Definitions =>
            [
                new(Create, "Sample", [s_code, s_hasDocument]),
                new(Update, "Sample", [s_name, s_note, s_changed], variableFields: true),
                new(Rename, "Sample", [s_name], variableFields: true),
            ];

        public IEnumerable<AuditEntity> Entities => [map];
    }
}
