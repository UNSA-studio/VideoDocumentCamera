# Cloud-only validation

Do not compile, publish, or execute compiled tests on the local device, including diagnostic harnesses.
Local activities are limited to source inspection, text edits, data-format parsing, and Git operations.
All application builds and regression runs must execute on a GitHub Actions Windows runner.
Do not change product versions, create tags or releases, upload installers, or update dev/ unless explicitly requested.
Ordinary pushes validate code only; publish_to_dev defaults to false and requires manual opt-in.
State.Contracts.Tests simulates UI, camera and encoder boundaries; Windows.Contracts.Tests exercises real Windows bitmap/storage/encoding contracts. Neither is a physical-camera display test.
