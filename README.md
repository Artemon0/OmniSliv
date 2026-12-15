# OmniSliv

OmniSliv — набор инструментов для Windows и Linux x64 с интерфейсом на Electron и бэкендом C#. В основной сборке доступны файловые инструменты, передача по QR, калькулятор, заметки и системные модули. Мессенджер временно отключён.

## Где что лежит

- В `artifacts/installer/` находятся онлайн- и офлайн-установщики.
- Ветка [`portable`](https://github.com/Artemon0/OmniSliv/tree/portable/portable) содержит актуальную сборку установщика в Git LFS.
- `desktop-source/` — интерфейс и приложение Electron. `backend-source/` — бэкенд C#.
- `installer/` и `Build-Installer.ps1` — сценарий и сборка установщика.
- `Build-Windows.ps1` — полная сборка приложения. Готовый ZIP появится в `artifacts/releases/`.

## Пульт Android

В локальной сети откройте «Телефон» в OmniSliv на ПК, включите связь и создайте QR-код. В приложении Android 0.2.3 отсканируйте код и подтвердите сопряжение. На ПК включите «Пульт» и разрешите управление мышью и клавиатурой. На телефоне нажмите «Пульт ПК». После подключения рядом с именем ПК появится задержка в миллисекундах. Для показа рабочего стола на ПК отдельно разрешите просмотр экрана.

Панель пульта загружается с подключённого ПК через тот же локальный шлюз, что и канал команд. При проверке в Chromium подмена главного документа через перехват запросов может привести к блокировке WebSocket из-за проверки доступа к локальной сети.

Для сборки нужны JDK 17 или новее, Android SDK 35 и Build Tools 35.0.0. Задайте JAVA_HOME и ANDROID_HOME. В PowerShell 7 запустите ./android-companion/Build-Apk.ps1, затем ./android-companion/tests/Test-Gateway.ps1 и ./Build-Windows.ps1.

Упаковщик Windows включает artifacts/android/OmniSliv-Android.apk, если он собран. Для другого APK задайте OMNISLIV_ANDROID_APK. Сохраняйте локальный ключ подписи для последующих обновлений.

## Установщики для Windows

Запустите `OmniSliv-Setup-<версия>-Offline.exe` для установки без интернета или `OmniSliv-Setup-<версия>-Online.exe` для скачивания файлов с GitHub. По умолчанию приложение устанавливается в `%LOCALAPPDATA%\Programs\OmniSliv` без прав администратора.

Сборка требует Inno Setup 7.1 или новее. Для офлайн-сборки запустите `./Build-Installer.ps1 -Offline -PortablePath 'C:\путь\к\OmniSliv-win32-x64' -Compiler 'C:\путь\к\ISCC.exe'`. Без `-PortablePath` скрипт использует локальную папку `portable/`.

Для онлайн-сборки запустите `./Build-Installer.ps1 -Compiler 'C:\путь\к\ISCC.exe'`. Скрипт читает метаданные Git LFS из текущего коммита ветки `portable` и закрепляет ссылки на этот коммит. Параметр `-PayloadCommit` позволяет пересобрать установщик для конкретного коммита. Установщик сверяет SHA-256 скачанных файлов. Оба EXE по умолчанию сохраняются в `artifacts/installer/`.

## Автообновление

Начиная с 0.2.17, сборки Windows x64 (установленная и ZIP) и Linux AppImage проверяют [последний релиз](https://github.com/Artemon0/OmniSliv/releases/latest) через 10 секунд после запуска и затем каждые 6 часов. Поддерживаются теги `vX.Y.Z` и `vX.Y.Z-fixN`. Черновики и предварительные релизы пропускаются.

Приложение загружает офлайн-установщик Windows или AppImage в фоне и сверяет размер и SHA-256 с данными GitHub. Когда обновление готово, в трее появляется «Выход и установка» с номером версии. Если крестик сворачивает окно в трей, выберите выход в меню трея. Дождитесь окончания установки перед повторным запуском. В Windows переносная версия обновляется в своей папке без создания ярлыков и записи в список установленных программ.

Версии до 0.2.17 нужно один раз обновить вручную. Для DEB, RPM и архива Linux остаётся ручная установка. Проверить логику обновления можно командой `node --test tests/updater.test.js`.

## Сборка на Windows

Нужны .NET 10 SDK, Node.js 22.12 или новее и PowerShell 7. Запустите из корня проекта:

```powershell
./Build-Windows.ps1
```

Готовые файлы находятся в `artifacts/releases/`: ZIP для Windows x64 и его контрольная сумма SHA-256. Распакуйте весь ZIP, затем откройте `OmniSliv.exe`. Сборка создаёт отдельный профиль OmniSliv.

## Linux x64

В [инструкции для Linux](LINUX.md) описаны установка DEB и RPM, запуск AppImage и ограничения отдельных функций. Для сборки всех трёх форматов после `bash Build-Linux.sh` выполните `bash Build-Linux-Packages.sh` в Ubuntu с rpm, cpio, desktop-file-utils, curl, Xvfb и xauth.

Распакуйте архив `OmniSliv-<версия>-linux-x64.tar.gz` и запустите `./OmniSliv-linux-x64/OmniSliv` в графическом сеансе. Отдельная установка .NET не требуется. Модули, зависящие от Windows API, в том числе виртуальная камера Windows, недоступны.

Готовые файлы из этого же архива доступны в [ветке portable-linux](https://github.com/Artemon0/OmniSliv/tree/portable-linux/portable). Для запуска из Git установите Git LFS и выполните следующие команды.

```bash
git lfs install
git clone --single-branch --branch portable-linux https://github.com/Artemon0/OmniSliv.git OmniSliv-linux
./OmniSliv-linux/portable/OmniSliv
```

Для сборки на Linux нужны .NET 10 SDK, Node.js 22.12 или новее, npm, tar, file и sha256sum. Выполните `bash Build-Linux.sh`. Архив и SHA-256 появятся в `artifacts/releases/`. Нативные библиотеки SQLite и ONNX Runtime находятся в `resources/backend/` рядом с исполняемым файлом.

## Публикация

При пуше любого нового тега [GitHub Actions](.github/workflows/release.yml) собирает обе платформы. После проверки сборок сценарий обновляет ветки `portable` (Windows) и `portable-linux` (Linux) через Git LFS и создаёт GitHub Release с ZIP для Windows, двумя установщиками, архивом для Linux и контрольными суммами SHA-256. Для записи в репозиторий используется встроенный `GITHUB_TOKEN`.

Пуш в `main`, pull request и ручной запуск без параметров проверяют сборки и сохраняют артефакты. При выпуске по тегу в релиз также включаются DEB, RPM и AppImage. Ручной запуск из `main` с параметром `existing_release` добавляет Linux-пакеты в указанный релиз из его проверенного TAR.GZ без замены существующих файлов. Версия в имёнах файлов берётся из `desktop-source/package.json`, название релиза — из тега.

## Дополнительные компоненты

Компонент виртуальной камеры лежит в `desktop-source/vendor/backend/` и попадает в сборку автоматически. При первом включении «Вебки с телефона» Windows 11 попросит один раз зарегистрировать его с правами администратора — в интерфейсе для этого есть кнопка «Установить камеру».

Чтобы собрать отдельный ZIP с DLL виртуальной камеры и ядром Game Booster, укажите папку с `booster-core.exe` и `VERSION`:

```powershell
./Build-Windows.ps1 -GameBoosterSource ./portable/resources/booster-core
```

Этот вариант сохраняется с суффиксом `-camera-booster`.

APK, ядро Game Booster и дополнительные Whisper-рантаймы требуют отдельного набора бинарных файлов. При наличии разрешения на использование этого набора задайте `OMNISLIV_EXTRA_RESOURCES` как путь к папке, содержащей `backend/`, `booster-core/` и `mobile/`, перед запуском сборки.

Для интеграций с собственным сервером задайте `OMNISLIV_SERVER_URL` с HTTPS-адресом с доверенным сертификатом. Локальный API работает на loopback и использует одноразовый ключ сеанса.

## Права и лицензии

Проект содержит исходники, восстановленные из дистрибутива OmniDesk 0.2.13, и изменения OmniSliv. Условия использования исходного кода и дополнительных бинарных компонентов определяют их правообладатели. См. [уведомления о сторонних компонентах](THIRD-PARTY-NOTICES.md).
