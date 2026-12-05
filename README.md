# VolleyLab VR 0.2

Автономный волейбольный VR-тренажёр для Meta Quest 3S. Версия 0.2 добавляет площадку с виртуальной подачей, отскоком от платформы рук и целевой зоной. Диагностика открывается при запуске.

## Запуск

Подготовьте [среду разработки](docs/environment.md) и выполните из корня проекта:

```powershell
./tools/VolleyLab.ps1 -Task Editor
./tools/VolleyLab.ps1 -Task Simulate
./tools/VolleyLab.ps1 -Task Test
./tools/VolleyLab.ps1 -Task Export
```

Команды открывают редактор, запускают симуляцию на ПК, прогоняют тесты и экспортируют отладочный APK соответственно. В симуляции 1–6 переключают позы, C запускает калибровку, T переключает площадку и диагностику, Пробел запускает подачу. На Quest команды выбираются направлением головы с удержанием.

- [Площадка 0.2 на Quest 3S](docs/user-guide/quest-0.2.md)
- [Тренировка приёма подачи 0.3 на Quest 3S](docs/user-guide/quest-0.3.md)
- [Инструкция к диагностике](docs/user-guide/quest-0.1.md)
- [Проверки физики мяча](docs/testing/results-0.2.md)
- [Архитектура физики мяча](docs/architecture/ball-physics.md)
- [Результаты проверок](docs/testing/results-0.1.md)
- [Схема архитектуры](docs/architecture/tracking.md)
- [Состояние проекта](docs/PROJECT_STATUS.md)
- [Ограничения](docs/KNOWN_ISSUES.md)
- [План разработки](docs/ROADMAP.md)
- [Сторонние лицензии](THIRD_PARTY_NOTICES.md)
