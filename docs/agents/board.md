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

## Default card type
A plain issue with no type label.

## Bug
Label `bug`. Narrative (steps to reproduce) in the issue body; no extra fields.

## Child placement
Labels and milestone, copied from the parent. The link is a `Part of #<parent>` reference in the child's body.

## Comment markup
Markdown (GitHub-flavored).

## Notes
Pull requests live on the same host: GitHub via `gh`.
