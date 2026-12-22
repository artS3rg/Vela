# Сборка для Windows x64

Нужны PowerShell 7, .NET Framework 4.8, .NET SDK 8 или новее и WebView2 Runtime. Из корня репозитория выполните команды в PowerShell.

~~~powershell
pwsh -NoProfile -File ./src/build.ps1
pwsh -NoProfile -File ./src/build.ps1 -Tests
~~~

Первая сборка загружает WebView2 SDK из NuGet с проверкой SHA-256. Результаты находятся в bin. Лицензия и уведомления WebView2 лежат в third-party. В обычной сборке отсутствуют точки входа тестового режима.

## Проверки

Для локальных сценариев нужен Node.js. Каждый сценарий создаёт временную папку внутри tests и запускает браузер с отдельным профилем. Сценарий восстановления также использует обычный EXE.

~~~powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /platform:x64 /out:tests\Probe.exe tests\Probe.cs
node tests/extensions.js
node tests/popup.js
node tests/privacy.js
node tests/connection.js
node tests/session.js
~~~

Сценарий connection.js использует локальный HTTP-сервер и отдельный тестовый прокси. Он проверяет маршруты в трёх режимах, адресную строку, сворачивание, возврат из другого окна, приватное окно, перезапуск и восстановление вкладок. Параметры Windows не изменяются.

Для отдельной проверки магазина можно запустить тест ниже. Он открывает страницу uBlock Origin Lite, при необходимости отклоняет необязательные cookie в тестовом профиле, получает пакет, проверяет подписи и контрольные случаи с подменой данных. Затем он устанавливает расширение в одноразовый профиль и удаляет его. Для проверки опубликованной версии замените store на online.

~~~powershell
$directory = New-Item -ItemType Directory -Path ("tests/run-" + [guid]::NewGuid().ToString("N"))
Copy-Item bin/VelaTests.exe $directory.FullName
$env:VELA_RELEASE_TEST = "store"
try {
    Start-Process -FilePath "$directory/VelaTests.exe" -ArgumentList "--portable" -Wait
    Get-Content "$directory/VelaData/checks.txt"
} finally { Remove-Item Env:\VELA_RELEASE_TEST }
~~~

## Подписанный выпуск

Публичный сертификат src/Vela.cer закреплён в программе. Для официального выпуска нужен соответствующий закрытый ключ из личного хранилища Windows владельца. Он не входит в исходники. На другой машине можно собрать и тестировать неподписанный EXE. Не коммитьте ключи, профиль или сохранённые данные. Для смены ключа требуется отдельный переходный выпуск, подписанный старым ключом, либо ручная переустановка.

1. Увеличьте AssemblyVersion в src/Program.cs. Последняя часть должна быть нулём. Обновите описание, запустите обе сборки и проверки, зафиксируйте изменения в Git.
2. Запустите `pwsh -NoProfile -File ./tools/sign.ps1` в профиле владельца. Скрипт подписывает EXE через Authenticode, затем подписывает имя продукта, номер версии и SHA-256 готового файла с помощью RSA и SHA-256. Открытый сертификат самоподписанный, поэтому Windows не строит для него доверенную цепочку.
3. Создайте тег vX.Y.Z для проверенного коммита, отправьте ветку и тег в artS3rg/Vela. Загрузите dist/Vela.exe и dist/Vela.update в один выпуск как черновик. Опубликуйте его как последний стабильный выпуск после загрузки обоих файлов.
4. Проверьте выпуск сценарием online из раздела выше. Он скачивает манифест и приложение и проверяет подпись. Обновлятор в обычной Vela устанавливает только версии новее текущей.

Формат CRX3 и идентификатор ключа магазина сверены с [форматом Chromium](https://chromium.googlesource.com/chromium/src/+/main/components/crx_file/crx3.proto) и [проверкой подписи Chromium](https://chromium.googlesource.com/chromium/src/+/main/components/crx_file/crx_verifier.cc).
