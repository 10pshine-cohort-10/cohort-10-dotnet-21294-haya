## Summary

<!-- What does this PR change and why? -->

## Type of change

- [ ] Feature
- [ ] Bug fix
- [ ] Refactor
- [ ] Chore / tooling / CI
- [ ] Documentation

## How was it tested?

<!-- Commands run, test names, manual steps. -->

- [ ] `dotnet build` and `dotnet test` pass
- [ ] Frontend `npm run lint`, `npm run build` and `npm test` pass (if frontend changed)

## Security checklist

- [ ] New endpoints have the correct `[Authorize]` / policy and object-level access checks
- [ ] Request DTOs are validated; no entity is bound directly from client input
- [ ] No raw SQL built from strings; sorting/filtering uses whitelisted fields
- [ ] No secrets, tokens, passwords or connection strings in code, config or logs
- [ ] Tests cover the security behaviour, including negative cases
- [ ] No new vulnerable packages (`dotnet list package --vulnerable`, `npm audit`)

## Screenshots (UI changes only)

## Related issue
