## Rules

- Create every git worktree under `.claude\worktrees\<branch-name>` in this repo, branching from `main` unless told otherwise.
- Write every card/issue and pull request, title and body, in English, whatever language the conversation or the parent card uses.
- A spec in `docs/specs/` whose work is merged is a closed record: leave it unchanged, and let code, tests and cards describe later behaviour.

## Agent skills

### Board

Cards are GitHub Issues in `gitPhate/Hector`. See `docs/agents/board.md`.

### Pull requests

GitHub via `gh`.

### Issue tracker

Issues are tracked in GitHub Issues (`gitPhate/Hector`) via `gh`. See `docs/agents/issue-tracker.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.
