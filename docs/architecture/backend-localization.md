# Localisation

The API answers in English or Vietnamese, chosen by `Accept-Language`.

## Behaviour

- `vi` and `en` are supported, including regional variants such as `vi-VN`.
- A missing, invalid or unsupported header falls back to English; the request is never rejected.
- Cookies and query strings have no effect.
- Error responses carry `Content-Language`, `Vary: Accept-Language` and `Cache-Control: no-store`.
- Only messages change. Codes, field names, stored values, audit records, business names and data
  culture do not.
- Audit filter labels stay English; clients translate the codes.

## Code

- The provider is
  [`AcceptLanguageUiCultureProvider`](../../src/Web/Infrastructure/Localization/AcceptLanguageUiCultureProvider.cs).
- Messages are `.resx` files with a `.vi.resx` beside each; tests require every key in both. See
  [result handling](result-handling.md#resource-backed-messages).
- Publish the Vietnamese satellite assemblies and keep invariant globalization mode off.
