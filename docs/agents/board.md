# Board

GitHub Issues, driven by `gh`.

## Org
`gitPhate/Hector` (same repository as the git remote).

## In-progress state
Label `in progress`. GitHub has no native state beyond open/closed, so a card is in progress when it carries this label.

## Commit reference
`#<id>`, found by the pattern `#[0-9]+`.

## Default card type
A plain issue with no type label.

## Bug
Label `bug`. Narrative (steps to reproduce) in the issue body; no extra fields.

## Child placement
Labels (except `in progress`) and milestone, copied from the parent. The link is a `Part of #<parent>` reference in the child's body.

## Comment markup
Markdown (GitHub-flavored).

## Notes
Pull requests live on the same host: GitHub via `gh`.
