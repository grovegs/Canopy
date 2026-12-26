# Claude Code fixtures

Recorded from **Claude Code 2.1.317** on 2026-11-07 (model `claude-sonnet-5-5`), driving
`claude -p` exactly as `ClaudeCodeAgent` does:

```text
claude -p --input-format stream-json --output-format stream-json --verbose \
  --model sonnet --permission-mode manual --permission-prompts none \
  --allowedTools Read --append-system-prompt "…"
```

The sample project had one file, `Assets/Scripts/Player/JumpConfig.cs`.

| Fixture                          | What happened                                                                                                                                          |
| -------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `tool-use-and-denied-edit.jsonl` | Two turns in one process. Turn 1 reads the file. Turn 2 tries `Edit`, which is denied (`system/permission_denied`) because nobody can approve prompts. |
| `interrupt.jsonl`                | A `control_request` with `subtype: interrupt` is sent after the first assistant event. The turn ends with `result/error_during_execution`.             |
| `resume.jsonl`                   | A new process with `--resume <session id from the first fixture>`. Same session id; `total_cost_usd` continues from the earlier process.               |

## Sanitized

Every event and key is kept so the parser sees the real shape, but machine-specific values were
replaced: the project path is `/projects/sample-game`, home paths use `/Users/dev`, and the
`system/init` lists that describe the recording machine (`mcp_servers`, `plugins`, `skills`,
`slash_commands`, `agents`, `tools`, `memory_paths`, `startup_timing`) were emptied or shortened.

Re-record when Claude Code's stream-json output changes, and update the version above.
