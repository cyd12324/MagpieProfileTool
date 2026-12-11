# Tests / 测试

Run from the repository root on Windows:

```powershell
.\build.ps1 -Tests
.\tests\TestRunner.exe
.\tests\BuildIntegration.ps1
.\tests\Integration.exe .\tests\isolated-runtime
```

The public source passed 315 synthetic checks and isolated graceful-restart/deletion integration tests on 2026-12-11. No personal configuration is required.

公开源码于 2026-12-11 通过 315 项合成数据检查及隔离进程重启、删除联调；不需要个人配置。
