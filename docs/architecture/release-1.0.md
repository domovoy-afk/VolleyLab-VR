# Архитектура, сценарии и алгоритмы VolleyLab VR 1.0

[Изображения шести схем для скачивания](figures). Редактируемые исходники Mermaid приведены ниже.

## Общая архитектура

```mermaid
flowchart LR
  Quest[Meta Quest 3S] --> XR[Godot OpenXR и OpenXR Vendors]
  XR --> Hands[Кисти, голова и доступные суставы тела]
  Sim[Симуляция на ПК] --> Poses[Позы и признаки источника]
  Hands --> Poses
  Poses --> Lab[Диагностика и тренировочные режимы]
  Lab --> Data[Локальные профили, история и измерения]
```

## Сценарий пользователя

```mermaid
flowchart LR
  Launch[Главное меню] --> Cal[Диагностика и калибровка]
  Launch --> Setup[Настройки серии]
  Cal --> Launch
  Setup --> Launch
  Launch --> Drill[Приём или блок]
  Drill --> Pause[Пауза и продолжение]
  Pause --> Drill
  Drill --> Repeat[Повтор при потере трекинга]
  Repeat --> Drill
  Drill --> Summary[Итог завершённой серии]
  Summary --> History[История с результатами]
```

## Распознавание платформы

```mermaid
flowchart LR
  Wrists[Свежие позы запястий] --> Validate{Источники и флаги валидны}
  Validate -->|Нет| Gray[Серый статус]
  Validate -->|Да| Forearms[Предплечья из XR или геометрической оценки]
  Forearms --> Measure[Расстояние, ориентация, симметрия и наклон]
  Measure --> Compare[Сравнение с профилями, если они есть]
  Compare --> State[Зелёный, жёлтый или красный статус]
```

## Контакт мяча с платформой

```mermaid
flowchart LR
  Start[Вылет] --> Advance[Траектория на шаге физики]
  Advance --> Tracking{Трекинг валиден}
  Tracking -->|Нет| Hold[Пауза, затем повтор по тайм-ауту]
  Tracking -->|Да| Sweep[Путь сферы относительно объёма платформы]
  Sweep -->|Нет контакта| Flight[Продолжить полёт или засчитать промах]
  Sweep -->|Есть контакт| Bounce[Отскок относительно нормали и скорости платформы]
  Bounce --> Landing[Приземление в круге цели или вне него]
```

## Оценка блокирования

```mermaid
flowchart LR
  Ready[Свежие ладони перед игроком] --> Set[Передача связующего]
  Set --> Hit[Удар выбранного нападающего]
  Hit --> Response[Отсчёт до видимого движения ладони]
  Hit --> Sweep[Проверка столкновения с обеими ладонями]
  Sweep -->|Контакт| Net[Проверка высоты и ширины перехода сетки]
  Sweep -->|Промах| Score[Результат попытки]
  Sweep -->|Трекинг потерян| Retry[Повтор с прежним счётом]
  Net --> Score
  Response --> Score
```

## Взаимодействие программных модулей

```mermaid
flowchart LR
  Tracking[OpenXrHands и HandFilter] --> Lab[TrackingLab]
  Lab --> Cal[PlatformDetector и CalibrationCapture]
  Cal --> Store[CalibrationStorage]
  Cal --> Serve[ServeDrill и ServeTrial]
  Lab --> Block[BlockDrill и BlockTrial]
  Serve --> Contact[PlatformContact]
  Block --> Contact
  Serve --> Series[TrainingSeries]
  Block --> Series
  Series --> History[TrainingProgress]
  Lab --> FPS[FrameTimingLog]
```

Сцены Godot отвечают за жизненный цикл, представление и обработку ввода. Чистые классы C# вычисляют геометрию, состояния попытки и счёт. Подробности содержат [архитектура трекинга](tracking.md), [физика мяча](ball-physics.md) и [протокол 1.0](../testing/results-1.0.md).

В 1.0.1 панель запускает автоочередь через те же методы, что и ручную попытку. Новая попытка планируется после увеличения числа засчитанных результатов. Пауза останавливает отсчёт, потеря трекинга сохраняет повтор текущего мяча. Пятый результат завершает обычную запись истории и отключает автоочередь.
