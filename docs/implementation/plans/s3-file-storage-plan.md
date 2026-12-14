# S3-compatible file storage plan

| Metadata | Value |
| --- | --- |
| Type | plan |
| Status | active |
| Owner | Binh Vo |
| Authority | [Coding standard](../../development/coding-standard.md); [configuration and secrets](../../operations/configuration-and-secrets.md) |
| Last reviewed | 2026-12-14 (checkpoints 1 and 2 built and tested; Supabase not tried) |

## Outcome and authority

The demo can store Tenant and Contract attachments without a paid cloud account. The only
`IFileStore` implementation today, `src/Infrastructure/Storage/BlobFileStore.cs`, speaks the Azure
Blob Storage API. This plan adds a second one that speaks the S3 API, selected by configuration.

Out of scope: moving existing files between stores, presigned or public URLs, multipart upload,
a cleanup job for unreferenced files, and any change to attachment limits, routes or permissions.
No database migration and no API contract change.

## Decisions

- 2026-12-14, owner: the demo stores files in Supabase Storage through its S3 endpoint, because
  the demo must cost nothing and need no payment card. Azure Blob Storage stays the default.

## Design

| Point | Choice | Reason |
| --- | --- | --- |
| Port | `IFileStore` is unchanged | Handlers and `TransactionBehaviour` stay as they are |
| Selection | `S3FileStore` when the `FileStorage:S3` section exists, else `BlobFileStore` | No provider switch to keep in step with the settings; a partly filled section fails at startup instead of falling back |
| Azure client | Registered only for `BlobFileStore` | An S3 deployment needs no `ConnectionStrings__blobs` |
| Settings | `ServiceUrl`, `Region`, `AccessKeyId`, `SecretAccessKey`, validated at startup | Same pattern as `IdempotencyOptions` |
| Transport | `ServiceUrl` must be HTTPS; HTTP only for a loopback host | Keys and files never cross a network in clear text |
| Bucket | `Services.FilesContainer`, created private by the operator; the adapter does not create it | Supabase has no S3 ACL or public access block calls, so the adapter could not prove a bucket is private |
| Missing file | `OpenReadAsync` returns null only for error code `NoSuchKey` | A missing bucket or a wrong endpoint must fail, not look like a missing file |
| Upload stream | `AutoCloseStream = false` | The caller owns the stream, as with the Blob store |
| Compatibility | Path-style addressing, checksums `WHEN_REQUIRED`, `UseChunkEncoding = false` | The AWS SDK v4 defaults target Amazon S3; Supabase does not document support for them |
| Shared behavior | An abstract `FileStore` holds `DeleteAfterCommitAsync` | Two stores need the same best-effort loop and log message |
| Package | `AWSSDK.S3` 4.x, version in `Directory.Packages.props` | Official client; no Aspire or DI extension package is needed |

Files:

```text
src/Infrastructure/Storage/FileStore.cs            new: abstract base, DeleteAfterCommitAsync
src/Infrastructure/Storage/BlobFileStore.cs        derives from FileStore
src/Infrastructure/Storage/S3FileStore.cs          new
src/Infrastructure/Storage/S3FileStoreOptions.cs   new: SectionName and AreValid
src/Infrastructure/DependencyInjection.cs          storage registration moves to AddFileStorage
```

`AppHost`, `TestAppHost` and the Web project do not change. Local development keeps Azurite.

## Checkpoints

Branch `feat/s3-file-store` from `main`, one pull request, one commit per checkpoint.

### 1. Share the best-effort delete

`refactor(infrastructure): share best-effort file deletion across stores`

- [x] Add `FileStore : IFileStore` with abstract `SaveAsync`, `OpenReadAsync` and `DeleteAsync`,
  and move `DeleteAfterCommitAsync` into it.
- [x] Derive `BlobFileStore` from it. No behavior change.
- [x] `BlobFileStoreTests` pass unchanged.

### 2. Add the S3 store

`feat(infrastructure): add s3 compatible file store`

- [x] Add the package, `S3FileStoreOptions`, `S3FileStore` and the registration.
- [x] Move the three behavior tests of `BlobFileStoreTests` into an abstract fixture that both
  stores run: save and replace, missing key, delete after commit. The private-container test stays
  with the Blob store.
- [x] Run the S3 fixture against `adobe/s3mock` with a pinned 5.x tag. The fixture adds the
  container and its `files` bucket to its own testing builder, so other test projects do not start
  it. MinIO is not used: its repository is archived.
- [x] S3 test: a missing bucket throws instead of returning null.
- [x] S3 test: the caller's stream is still open after `SaveAsync`.
- [x] Unit tests in `tests/Infrastructure.UnitTests/Configuration`: invalid options are rejected
  (missing value, plain HTTP to a remote host), and the section decides which store is resolved.
- [x] Update the file storage section of
  [configuration and secrets](../../operations/configuration-and-secrets.md): both providers, the
  settings, and that the S3 bucket must exist and be private.

Checks before each commit: build with no warnings, `dotnet csharpier check .`,
`Infrastructure.UnitTests` and `Infrastructure.IntegrationTests`. Checkpoint 2 adds
`Application.FunctionalTests`, because it changes the registration every command resolves. The full
suite runs once on the pull request.

### 3. Verify against Supabase

Manual, after the merge, with synthetic files only.

- [ ] Create a Supabase project used only by BHMS, in Singapore, and confirm that no payment card
  is asked for.
- [ ] Create the private bucket `files`, and S3 access keys in the storage settings.
- [ ] Set `FileStorage__S3__ServiceUrl`
  (`https://<project_ref>.storage.supabase.co/storage/v1/s3`), `__Region`, `__AccessKeyId` and
  `__SecretAccessKey` as secrets of the deployment. These keys bypass row level security and reach
  every bucket of the project, so they stay on the server.
- [ ] Upload, download, replace and delete an attachment through the API.
- [ ] Confirm that the file cannot be read without credentials.

Passing S3Mock tests does not show that Supabase accepts the requests; this checkpoint does.

## Risks

- A free Supabase project pauses after a week without activity. Uploads and downloads fail until
  it is resumed, so resume it before a demonstration.
- The free plan allows 1 GB of storage and 5 GB of egress.
- The download response of the S3 store is not seekable, so the API sends it without a
  `Content-Length`.

## Status and evidence

Checkpoints 1 and 2 are implemented and tested against Azurite and S3Mock. Checkpoint 3 has not run;
record its Supabase results here.
