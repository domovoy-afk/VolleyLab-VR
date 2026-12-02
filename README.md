# VolleyLab VR 0.1

Автономный волейбольный VR-тренажёр для Meta Quest 3S. Первый прототип проверяет оптическое отслеживание рук и распознавание платформы нижнего приёма.

## Запуск

Подготовьте [среду разработки](docs/environment.md) и выполните из корня проекта:

```powershell
./tools/VolleyLab.ps1 -Task Editor
./tools/VolleyLab.ps1 -Task Simulate
./tools/VolleyLab.ps1 -Task Test
./tools/VolleyLab.ps1 -Task Export
```

Команды открывают редактор, запускают симуляцию на ПК, прогоняют тесты и экспортируют отладочный APK соответственно. В симуляции клавиши 1–5 переключают позы, C запускает калибровку, L включает лог. На Quest команды выбираются направлением головы с удержанием.

- [Инструкция для Quest 3S](docs/user-guide/quest-0.1.md)
- [Результаты проверок](docs/testing/results-0.1.md)
- [Схема архитектуры](docs/architecture/tracking.md)
- [Состояние проекта](docs/PROJECT_STATUS.md)
- [Ограничения](docs/KNOWN_ISSUES.md)
- [План разработки](docs/ROADMAP.md)
- [Сторонние лицензии](THIRD_PARTY_NOTICES.md)
