# Recordings

Output of the real Claude CLI 2.1.358, driven with the arguments in `ClaudeAgent`. The model behind it was a local mock API, so the text is made up, but every line was written by the CLI. `system` lines are shortened and paths replaced. `initialize.jsonl` keeps only the models and some of the commands of the answer.

`usage-without-limits.jsonl` is the answer to `get_usage` without a subscription, and `usage-not-answered.jsonl` with a made-up one, whose limits the CLI could not read. An answer with limits needs a real account, so the tests for it follow the types of the Agent SDK 0.3.358.
