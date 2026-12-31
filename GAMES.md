# Проверенные игры / Tested games

**Русский** · [English](#english)

Протестировано в этих играх при разных условиях: на эмуляторах, с ReShade, с HDR, в полноэкранном режиме. В других тоже в теории всё должно работать. Если нет, прошу вас [прислать отчёт об ошибке](https://github.com/404diavol-dotcom/prismation-lens/issues/new?template=bug.yml): в настройках программы для этого есть кнопка.

| Игра | Условия | Что было трудного |
|---|---|---|
| **Yakuza 0 Director's Cut** | полный экран, много диалогов | Закрываешь перевод крестиком, а игра принимает щелчок и листает диалог. Исправлено. Японские вывески программа сама не читает, их нужно обвести рамкой |
| **Bloodborne** | порт на ПК на основе эмулятора shadPS4, с ReShade | Игра сворачивалась после каждого перевода, а ReShade заново показывал свою подсказку. Помогла [настройка из README](README.md#если-что-то-не-так) |
| **Red Dead Redemption 2** | белые субтитры на фоне травы и листвы | Слова слипались и искажались. Распознавание доработано |
| **Demon's Souls** | версия для PS5 на эмуляторе KytyPS5 | Субтитры сливались с одеждой и доспехами. Распознавание доработано |
| **MOUSE: P.I. For Hire** | HDR через ReShade и RenoDX | Картинка тускнела при переводе, теперь остаётся такой же яркой. Однажды она зависала после возврата в игру: помогли `ForceBorderless=1` и `PreventFullscreen=1` в разделе `[renodx]` файла `ReShade.ini` |
| **Thief: The Dark Project Remastered** | полный экран, HDR через ReShade | Вместо игры появлялся старый кадр, и она не останавливалась. Исправлено. На полном экране с Vulkan монитор гаснет, переключая HDR, а с Direct3D 11 игра вылетала. Без этого обходится окно на весь экран с Direct3D 11: `v_windowmode "0"` и `r_rhirenderfamily "d3d11"` в файле `kexengine.cfg`. Рукописный шрифт записок Windows не читает, поэтому программа находит слова сама, а читает их Gemini |

## English

Tested in these games under different conditions: on emulators, with ReShade, with HDR, in fullscreen. In theory, everything should work in other games too. If it does not, please [send a bug report](https://github.com/404diavol-dotcom/prismation-lens/issues/new?template=bug.yml): there is a button for it in the program's settings.

| Game | Conditions | What was tricky |
|---|---|---|
| **Yakuza 0 Director's Cut** | fullscreen, lots of dialogue | Closing the card with the cross also clicked inside the game and skipped a line. Fixed. The program does not read Japanese signs itself, draw a frame around them |
| **Bloodborne** | PC port based on the shadPS4 emulator, with ReShade | The game minimized itself after every translation, and ReShade showed its hint again. The [setting from the README](README.md#if-something-goes-wrong) helped |
| **Red Dead Redemption 2** | white subtitles over grass and leaves | Words stuck together or came out garbled. Recognition was improved |
| **Demon's Souls** | the PS5 version on the KytyPS5 emulator | Subtitles blended with clothes and armour. Recognition was improved |
| **MOUSE: P.I. For Hire** | HDR through ReShade and RenoDX | The picture got dimmer during a translation, now it stays just as bright. Once it hung after returning to the game: `ForceBorderless=1` and `PreventFullscreen=1` in the `[renodx]` section of `ReShade.ini` helped |
| **Thief: The Dark Project Remastered** | fullscreen, HDR through ReShade | An old frame appeared instead of the game, and the game did not stop. Fixed. In fullscreen with Vulkan the monitor goes dark while switching HDR, and with Direct3D 11 the game crashed. A borderless window with Direct3D 11 avoids both: `v_windowmode "0"` and `r_rhirenderfamily "d3d11"` in `kexengine.cfg`. Windows cannot read the handwriting in the notes, so the program finds the words and Gemini reads them |
