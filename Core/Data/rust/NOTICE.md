# NOTICE — мини-пак `rust` (OptiVerf)

Мини-пак `rust` и профили `builtin.rust` / `builtin.rust-competitive` являются собственной прослойкой OptiVerf (лицензия `Proprietary`, © OptiVerf Team).

## Внешние данные и атрибуция

| Источник | Репозиторий | Commit | Лицензия | Что использовано |
|---|---|---|---|---|
| OpenBoosterX | https://github.com/reversedsolutions/OpenBoosterX | `0bded86711aeeb6d458773cfdd75b09245175429` | MIT | Сверка имён процессов `RustClient.exe` / `Rust.exe` по `src/BoosterX/Resources/Data/Json/NameExeList.json` и списку `RustClient.exe` в `src/BoosterX/Modules/AppFeatures/Modules/Cs2/BoosterXService.cs`. Rust-специфичных твиков в OpenBoosterX нет. |

## Важно

- В мини-паке нет скопированных Rust-специфичных твиков из OpenBoosterX или иных репозиториев: все твики `rust.*` и оба профиля написаны для OptiVerf и подлежат проверке на реальной системе с Rust (Steam AppID 252490) и Easy Anti-Cheat.
- Универсальные твики Windows (паки `core`, `gaming`, `network`, `power` и др.) в мини-пак не входят и не изменяются; профиль `builtin.rust` лишь ссылается на нужные ему твики и Guard-правило.
- `rust.gpu-preference` и `rust.fso-off` меняют только пользовательские настройки HKCU для выбранного exe; файлы игры, драйверы и процесс игры не изменяются.
- `rust.nagle-off` — опциональный расширенный твик для TCP-потоков; игровой трафик Rust в основном UDP, поэтому измеримый эффект не гарантируется.
- `rust.hags-on` — системный твик, требует перезагрузки и в Guard 1.0 автоматически не применяется.
