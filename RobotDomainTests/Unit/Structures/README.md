# RobotDomain structures unit tests

## Overview

Unit tests of how components attach (namespace `RobotDomainTests.Unit.Structures`). They
cover `Link` and `Attachment` of
[RobotDomain.Structures](../../../RobotDomain/Structures/README.md).

## Interface

### `ComponentAttachmentTests`

Checks the parent and child links of a base link and a thorax link joined by
one `Attachment`.
File: `ComponentAttachmentTests.cs`.

| Test | What it checks |
|---|---|
| `GivenBaseLinkAndAttachedLink_WhenGetChildrenOfBase_ThenReturnsAttachment` | `Attachment.NewBetween` adds the attachment to the base link's `Children`. |
| `GivenBaseLinkAndAttachedLink_WhenGetChildOfAttachment_ThenReturnsAttachment` | The attachment's `Child` is the attached link. |
| `GivenBaseLinkAndAttachedLink_WhenGetParentOfAttachment_ThenReturnsBaseLink` | The attachment's `Parent` is the base link. |
| `GivenBaseLinkAndAttachedLink_WhenGetParentOfLink_ThenReturnsAttachment` | The attached link's `Parent` is `Some` attachment. |
| `GivenBaseLinkAndAttachedLink_WhenGetParentOfBaseLink_ThenReturnsNone` | The base link's `Parent` is `None`. |
| `GivenBaseLinkAndAttachedLink_WhenGetTransformOfChildId_ThenReturnsTransformOfAttachment` | `Link.GetTransformOf(childId)` returns the attachment's transform (position within 1e-6 m, rotation by `IsRotationAlmostEqual`). |
| `GivenBaseLinkAndAttachedLink_WhenGetTransformOfNonChildId_ThenThrowsChildNotFoundException` | `GetTransformOf` an id that is no child throws `ChildNotFoundException`. |

## Invariants

- Each test gets a fresh base link, thorax link and attachment from the
  constructor (xUnit creates one instance per test), so tests do not share
  link state.

## Side Effects

- None.

## Verification

- Run: `dotnet test RobotDomainTests\RobotDomainTests.csproj --filter "FullyQualifiedName~RobotDomainTests.Unit.Structures"`
