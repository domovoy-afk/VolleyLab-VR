# Среда разработки VolleyLab VR 0.1

Проверено 2 декабря 2026 года на Windows. Инструменты проекта находятся в `.toolchain/`.
Git 2.56.0.windows.4 и VS Code 1.109.5 уже были доступны. Существующий Java 8 не используется.
Проект компилировался и запускался на ПК с NVIDIA RTX 4070; автономную производительность следует замерить на Quest 3S.

| Компонент | Проверенная версия | Официальный источник |
|---|---|---|
| Godot .NET (Windows x86-64) и Android-шаблоны .NET | 4.7.2-stable, ed1daf0bf | [Godot](https://godotengine.org/download/archive/4.7.2-stable/) |
| .NET SDK | 10.0.404, проект на net8.0, Android на net9.0 | [Microsoft](https://dotnet.microsoft.com/download/dotnet/10.0) |
| JDK | Temurin 17.0.21.1+2 | [Adoptium](https://adoptium.net/temurin/releases/?version=17) |
| OpenXR Vendors | 5.2.0-stable. Минимум для GDExtension — Godot 4.6 | [Релиз](https://github.com/GodotVR/godot_openxr_vendors/releases/tag/5.2.0-stable) |
| Android | CLI 19.0, Platform Tools 37.0.3, платформы 35/36, Build Tools 35.0.1/36.1.0, NDK 28.1.13356709, CMake 3.10.2.4988404 | [Google](https://developer.android.com/tools) |
| Gradle Android-экспорта | Wrapper 8.11.1, AGP 8.6.1, из шаблона Godot | [Android Gradle Plugin](https://developer.android.com/build/releases/gradle-plugin) |

Архивы Godot, шаблонов, OpenXR Vendors, Temurin, SDK .NET и Android CLI сверены с опубликованными контрольными суммами. Для Meta подключён ABI arm64-v8a. Итоговый APK содержит target SDK 35 и compile SDK 36. Godot XR Tools и Blender для 0.1 не потребовались. Условия и источники перечислены в [таблице лицензий](licenses/components.md).

## Воспроизведение на Windows

1. Скачайте указанные версии по официальным ссылкам. Распакуйте Godot .NET в `.toolchain/godot/`, .NET SDK в `.toolchain/dotnet/`, Temurin в дочернюю папку `.toolchain/jdk/`, Android SDK в `.toolchain/android/`. Для command-line tools 19.0 сохраните структуру `cmdline-tools/19.0/bin`. Используйте инструменты SDK для установки перечисленных компонентов и принятия условий SDK.
2. Рядом с исполняемым файлом Godot создайте пустой файл `_sc_`, чтобы редактор хранил настройки локально. Поместите содержимое каталога `templates` в `editor_data/export_templates/4.7.2.stable.mono`. Для Quest нужны `android_source.zip`, `android_debug.apk`, `android_release.apk` и `version.txt`.
3. Сверьте SHA-256 файла `godotopenxrvendorsaddon.zip` с `2a3958fff0de2dbdc4f1a036b5e4cfcea12ae7e45f8deebf4b45e5e9718c4e35`. Из архива скопируйте папку `asset/addons/godotopenxrvendors` в `app/addons`, включая скрытую `.bin`.
4. Запустите `./tools/VolleyLab.ps1 -Task Editor`. В Editor Settings → Export → Android укажите абсолютные пути к JDK и Android SDK внутри `.toolchain`, затем закройте редактор.
5. Из корня проекта запустите `./tools/VolleyLab.ps1 -Task Test` и `./tools/VolleyLab.ps1 -Task Export`. Первый запуск восстанавливает закреплённые зависимости через NuGet и Gradle. Команда экспорта создаёт локальный отладочный ключ, использует пресет «Quest 3S» и проверяет подпись и ABI. Новый APK появляется в `artifacts/`.

Скрипт задаёт `DOTNET_ROOT`, `DOTNET_CLI_HOME`, `NUGET_PACKAGES`, `JAVA_HOME`, `ANDROID_HOME`, `GRADLE_USER_HOME` и `PATH` для текущего процесса. Системные значения сохраняются. Настройки редактора, SDK, Gradle-кэш, скомпилированные файлы и ключи исключены из Git.

Для релизной сборки 1.0 запустите `./tools/VolleyLab.ps1 -Task Export -Release` с переменными `GODOT_ANDROID_KEYSTORE_RELEASE_PATH`, `GODOT_ANDROID_KEYSTORE_RELEASE_USER` и `GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD`. Для обновления существующей установки нужна совместимая подпись. Android-параметры инструментов и Gradle-кэш остаются внутри `.toolchain`. Если Windows блокирует чтение JAR в старом процессе Gradle, остановите процесс проекта и повторите из новой сессии.
