# dsh-operating-contract

DSH profile plugin that injects the DSH Launcher **操作约定 v2** context into the first step of the first turn of every user session.

- UI row: `上下文注入 · operating-contract`
- Injection point: `agent/pre-step` waterfall, only when `turn === 1 && step === 1`
- Subagent sessions are skipped; a session that already carries the source kind is never injected twice.
- It does not modify any preset YAML or any file under the installed dsh packages.

## Install (isolated to the target profile)

```powershell
$env:DSH_HOME = "D:\DSH-Clean\home"
& "D:\DSH-Clean\app\node_modules\.bin\dsh.cmd" plugin --profile web add "file:D:/DSH-Clean/plugins/dsh-operating-contract"
```

Restart DSH afterwards; the first turn of a new session will include the context.
Uninstall with `dsh plugin --profile web remove dsh-operating-contract`.
