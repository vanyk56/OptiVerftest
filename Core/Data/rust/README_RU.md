# `data/rust/` — мини-пак и профили Rust

Опциональный первоклассный игровой слой OptiVerf для **Rust** (Steam AppID `252490`). Универсальная оптимизация Windows не меняется. Полная спецификация — `docs/13_RUST_PROFILE_RU.md`.

## Состав

| Файл | Назначение |
|---|---|
| `pack.json` | Манифест мини-пака `rust` (версия 1.0.0, зависит от `gaming >= 1.0.0`, атрибуция OpenBoosterX) |
| `rust.tweaks.json` | 5 твиков `rust.*`: `rust.gpu-preference`, `rust.game-mode-on`, `rust.fso-off`, `rust.hags-on`, `rust.nagle-off` |
| `rust.ovprofile.json` | Безопасный профиль `builtin.rust` (без перезагрузки, только от сети, EAC-safe) |
| `rust-competitive.ovprofile.json` | Расширенный профиль `builtin.rust-competitive` (FSO off, HAGS on, Nagle off; вручную, перезагрузка) |
| `guard.rust.json` | Guard-правило `guard.rust` для `RustClient.exe` (schema `optiverf.guard.rule/1`, `profileId: builtin.rust`) |
| `guard.rust.legacy.json` | Guard-правило `guard.rust-legacy` для легаси `Rust.exe` |
| `NOTICE.md` | Атрибуция и заметки о лицензиях |
| `README_RU.md` | Этот файл |

## Быстрый старт

1. Примените привычную универсальную оптимизацию Windows (паки `core`, `gaming`, `network`, `power` и т. д. — по желанию).
2. Примените `builtin.rust`: проверьте, что Guard-правило `guard.rust` включено. При необходимости укажите путь к `RustClient.exe` для `rust.gpu-preference`.
3. Запустите Rust через Steam; после выхода Guard вернёт схему питания и Game Mode.
4. Для расширенного уровня: сделайте baseline-замер, вручную примените `builtin.rust-competitive`, перезагрузитесь и повторите замер по протоколу из `docs/13_RUST_PROFILE_RU.md` §6.

## Ограничения

- Никаких инъекций, хуков, чтения памяти, правок файлов игры, неподписанных драйверов и отключения EAC/Steam/сетевых/крипто-служб.
- HAGS — общесистемный твик, требует перезагрузки, Guard 1.0 его не применяет.
- Nagle off относится к TCP и часто не даёт эффекта для UDP-трафика Rust; при неразрешённом `ifGuid` шаг пропускается.
- `rust.gpu-preference` и `rust.fso-off` меняют только HKCU-настройки для выбранного exe; при переносе игры путь нужно указать заново.
