
## Spec Workflow

- Before implementing a major feature or behavior change, update the relevant file in `specs/`.
- Keep specs split by major feature area.
- Spec checklist items use `- [ ]` for pending work and `- [X]` for implemented work.
- If behavior changes, reflect it in the specs in the same change set.
- Treat `specs/` as a maintained contract, not a one-time planning artifact.

## Testing Requirements

- Every major feature requires end-to-end browser coverage.
- End-to-end tests must run against a real backend.
- End-to-end tests must run against a real PostgreSQL database.
- Do not replace PostgreSQL with an in-memory database for feature validation.
- Major features must also be manually exercised in a browser after implementation.
- Manual testing should include real UI interactions such as clicking, typing, sharing links, drawing, selecting, and collaboration flows.
- Regressions against existing spec behavior should block completion.

## Agent Working Style

- Prefer small, coherent changes that map clearly to spec items.
- Keep code quality high; do not take shortcuts that weaken maintainability.
- Avoid duplicating code when a shared abstraction belongs in the backend or common layers.
- When adding functionality, think through future extension points.
- If implementation and spec diverge, fix the spec or the code explicitly rather than leaving them inconsistent.

## Current Spec Files

(to be defined)