# Audit visibility

What each reader sees in an audit event. Values are masked using the reader's current access, not
the actor's access at the time.

## Rules

- A field not listed below is hidden from everyone, including the Owner.
- An unknown or mismatched action shows no values, reasons or references, but stays searchable.
- The actor's role and capabilities at the time are shown only to the Owner or someone with
  `access.users.manage` at that Property. `actorAccessSnapshot.isRedacted` says something is hidden.
- Current names follow the reader's scope; User names are shown only to the Owner.

## Visible fields

| Action | Resource | Allowed change values | Requirement | Reason / reference |
| --- | --- | --- | --- | --- |
| property.create / building.create / floor.create | Respective hierarchy type | Code, Status | Audit reader | Both hidden |
| property.update | Property | Name; Address/Description markers `set`/`unset` | Owner or property.read | Both hidden |
| building.update | Building | Name | Owner or property.read | Both hidden |
| floor.update | Floor | Name, DisplayOrder | Owner or property.read | Both hidden |
| room.create | Room | Code, Status | Audit reader | Both hidden |
| room.update | Room | TypeLabel, Area, Capacity, BuildingId, FloorId; CurrentRentalAmount | Owner or property.read; rent: Owner or property.manage | Both hidden |
| property/building/floor/room status.set | Respective hierarchy type | Status | Audit reader | Reason: Owner or property.manage; reference: safe code |
| tenant.create | Tenant | HasIdentityDocument | Owner or tenant.read | Both hidden |
| tenant.update | Tenant | ChangedFields (names only); PreviousDocumentNumber | Owner or tenant.read; number: Owner or tenant.sensitive.read | Reason: Owner or tenant.manage |
| tenant.link | Tenant | None | — | Both hidden |
| tenant.end_link | Tenant | None | — | Optional reason: Owner or tenant.manage |
| tenant.status.set | Tenant | Status | Owner or tenant.read | Reason: Owner or tenant.manage |
| tenant.attachment_set / tenant.attachment_remove | Tenant | Side | Owner or tenant.sensitive.read | Both hidden |
| contract.update | Contract | ChangedFields (names only) | Owner or contract.read | Both hidden |
| contract.deposit_record | Contract | Method | Owner or contract.read | Both hidden |
| contract.deposit_void | Contract | None | — | Reason: Owner, deposit.record or contract.read |
| contract.cancel | Contract | None | — | Reason: Owner, contract.manage or contract.read |
| contract.close | Contract | RoomTarget | Owner or contract.read | Reason: Owner, contract.manage or contract.read |
| contract.create, contract.submit, contract.revise, contract.participants_save, contract.activate, contract.move_in_confirm, contract.attachment_add, contract.attachment_remove | Contract | None | — | Both hidden |
| identity.bootstrap_owner | User | IsActive, Role | Owner | Both hidden |
| identity.user.create | User | IsActive, IsGlobalOwner, Profile marker `Created`, Assignments | Owner | Reason: Owner; reference hidden |
| identity.user.profile.update | User | DisplayName marker `Changed` | Owner | Reason: Owner; reference hidden |
| identity.user.status.set | User | IsActive | Owner | Reason: Owner; reference hidden |
| identity.user.password.reset | User | None | — | Reason: Owner; reference hidden |
| identity.user.password.change | User | None | — | Both hidden |
| access.user.replace | User | IsGlobalOwner, Assignments | Owner | Both hidden |

To add a module, declare its fields and requirements in an `IAuditDefinitionProvider` and add tests
for the masking. See [audit](audit-core-implementation.md).
