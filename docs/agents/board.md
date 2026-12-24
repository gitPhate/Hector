# Board

GitHub Issues, driven by `gh`.

## Org
`gitPhate/Hector` (same repository as the git remote).

## Status
Native issue status (GitHub public preview): `Backlog`, `Todo`, `In progress`, `In review`. Closing sets `Done`, `Not planned` or `Duplicate`. New issues start in `Backlog`.

Read: `gh api repos/gitPhate/Hector/issues/<id> --jq .status.name`.
Set: `gh api -X PATCH repos/gitPhate/Hector/issues/<id> -f status="In progress"`.

Linking a draft PR moves the issue to `In progress`, and linking an open PR moves it to `In review`; GitHub does this automatically.

## Commit reference
`#<id>`, found by the pattern `#[0-9]+`.

## Card link
A closing line in the PR description: `Closes #<id>`.

## Card type
GitHub issue type: `Task`, `Bug` or `Feature`. Default `Task`.

Set: `gh issue edit <id> --type <name>`. Remove: `gh issue edit <id> --remove-type`.

## Bug
Issue type `Bug`. Narrative (steps to reproduce) in the issue body; no extra fields.

## Area
Every new issue gets one `area/<name>` label per project it touches: `gh issue create --label area/<name>`, or `gh issue edit <id> --add-label area/<name>`.

`<name>` is the project name without the `Hector.` prefix, lowercase, with `/` for each remaining dot: `Hector.Excel` is `area/excel`, `Hector.Data.PostgreSQL` is `area/data/postgresql`. `Hector` itself is `area/core`. A test project counts as the project it tests. Solution-wide work (build, code style) gets no area label.

Missing label: `gh label create area/<name> --color C5DEF5 --description "<project> project"`.

## Child placement
Milestone and labels, copied from the parent, except `area/*`, which follows the child's own projects (see **Area**). The link is the native parent relationship (sub-issue), shown under Relationships: `gh issue create --parent <parent>` for a new child, `gh issue edit <id> --parent <parent>` for an existing one.

## Comment markup
Markdown (GitHub-flavored).

## Notes
Pull requests live on the same host: GitHub via `gh`.
