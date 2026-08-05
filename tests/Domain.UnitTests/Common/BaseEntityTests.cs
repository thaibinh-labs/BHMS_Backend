using BHMS_Backend.Domain.Common;
using NUnit.Framework;
using Shouldly;

namespace BHMS_Backend.Domain.UnitTests.Common;

public class BaseEntityTests
{
    [Test]
    public void ShouldManageDomainEventQueue()
    {
        var entity = new TestEntity();
        var firstEvent = new TestEvent();
        var secondEvent = new TestEvent();

        entity.DomainEvents.ShouldBeEmpty();

        entity.AddDomainEvent(firstEvent);
        entity.DomainEvents.ShouldHaveSingleItem().ShouldBeSameAs(firstEvent);

        entity.RemoveDomainEvent(firstEvent);
        entity.DomainEvents.ShouldBeEmpty();

        entity.AddDomainEvent(firstEvent);
        entity.AddDomainEvent(secondEvent);
        entity.ClearDomainEvents();
        entity.DomainEvents.ShouldBeEmpty();
    }

    private sealed class TestEntity : BaseEntity;

    private sealed class TestEvent : BaseEvent;
}
