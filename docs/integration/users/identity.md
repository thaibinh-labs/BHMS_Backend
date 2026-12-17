# Sign-in API

Built on ASP.NET Core Identity with protected bearer tokens. Fields are in the API reference at
`/scalar`.

## Routes

| Route | Access | Purpose |
| --- | --- | --- |
| `POST /api/v1/users/login` | Anonymous | Get access and refresh tokens |
| `POST /api/v1/users/refresh` | Anonymous | Get a new pair |
| `POST /api/v1/users/logout` | Signed in | End all sessions on every device |
| `GET /api/v1/users/me` | Signed in | Current user and global capabilities |
| `POST /api/v1/users/change-password` | Signed in | Change password and end sessions |

## Rules

- There is no registration and no multi-factor sign-in.
- A failed login returns the same 401 whatever the reason.
- Access tokens last 1 hour, refresh tokens 14 days. Treat a 401 as the source of truth.
- Passwords need 8 characters plus the Identity defaults. Five failures lock the account for 15
  minutes.
- Logout, password change or reset and deactivation invalidate existing tokens.
- Rate limits per minute: login 10 and refresh 60 per IP, password changes 10 per user.
- Token keys are stored unencrypted in the `DataProtectionKeys` table, so restrict access to it.

## First Owner

Set `Identity:BootstrapOwner:Enabled`, `Email` and `Password` in user secrets or deployment
secrets, start the app, sign in, then remove all three.

```powershell
dotnet user-secrets set "Identity:BootstrapOwner:Enabled" "true" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Email" "<owner-login>" --project src/Web
dotnet user-secrets set "Identity:BootstrapOwner:Password" "<one-time-password>" --project src/Web
dotnet run --project src/AppHost
```

Nothing happens if an active Owner already exists. Outside Development, apply migrations first.
