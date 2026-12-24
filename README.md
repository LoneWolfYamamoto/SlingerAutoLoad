# Slinger Auto Load (SlingerAutoLoad) 1.0.2

Loads slinger ammo lying near your hunter into the slinger automatically, without the pickup animation. F11 turns automatic pickup on and off, and Insert picks up one nearby ammo.

## What it does

- Loads slinger ammo lying near your hunter into the slinger without the pickup animation. The game shows its usual "obtained" message and plays the loading sound, as with a manual pickup.
- Automatic pickup is on by default. Every 0.25 s it looks for ammo within 15 m and 3 m up or down, and only takes ammo of the type that is in the slinger now (while there is room for more), or any type when the slinger is empty. Ammo that does not fit is dropped at your feet as a pile, as with a manual pickup.
- By default it also loads ammo during attacks, dodges, jumps and landings and while taking damage (`PickWhileDrawn`). It does not load while you fire the slinger, use the clutch claw or use the capture net.
- It works only for your own hunter, and only in quests and expeditions. It does nothing in Astera, Seliana, your room or the training area.

## Requirements

- Monster Hunter: World: Iceborne (PC / Steam), game version 15.23 (build 421810).
- SharpPluginLoader 2.0.0 (https://github.com/Fexty12573/SharpPluginLoader) and the .NET 8 runtime. With another version of SharpPluginLoader some features may switch themselves off.

## Installation

1. Install SharpPluginLoader 2.0.0 first.
2. Extract the zip into the game folder (the folder that contains `MonsterHunterWorld.exe`), so that `nativePC\plugins\CSharp\SlingerAutoLoad\SlingerAutoLoad.dll` exists.
3. The config file `nativePC\plugins\CSharp\SlingerAutoLoad\SlingerAutoLoad.json` is created on the first start. Edit it while the game is closed.

## Usage

- `F11`: turns automatic pickup on and off. A chat line shows the new state, and the choice is saved in the config file, so it is kept the next time you start the game.
- `Insert`: loads the nearest ammo within range once. This works also while automatic pickup is off. Like a manual pickup, it may load a different ammo type; the ammo that was in the slinger is then dropped at your feet.
- Change the keys with `ToggleKey` (default `"F11"`) and `PickupKey` (default `"Insert"`). Key names: `F1` to `F12`, `Insert`, `Delete`, `Home`, `End`, `PageUp`, `PageDown`, `Pause`, `NumPad0` to `NumPad9`, or a single letter or digit. `""` means no key.
- `F5` opens the settings menu: change automatic pickup on/off, the pickup range (`RangeMeters`), the height difference (`MaxHeightMeters`) and which ammo types are picked up during play. Changes are saved to this mod's config file.

## Settings

Ammo type numbers for `SkipTypes`: `0` Stone, `1` Redpit, `2` Brightmoss, `3` Scatternut, `9` Torch Pod, `10` Dung Pod, `12` Flash Pod, `13` Screamer Pod, `14` Bomb Pod, `15` Piercing Pod, `16` Thorn Pod, `17` Dragon Pod, `26` Crystalburst, `27` Puddle Pod.

| Setting | Default | Description |
|---|---|---|
| `Name` | `"SlingerAutoLoad"` | Config name used by SharpPluginLoader. Do not change. |
| `Version` | `"2"` | Config format field of SharpPluginLoader, not the mod version. Leave it as it is. |
| `Enabled` | `true` | Automatic pickup. `F11` switches it and saves the file. |
| `ToggleKey` | `"F11"` | Key that turns automatic pickup on and off. |
| `PickupKey` | `"Insert"` | Key that loads the nearest ammo once, also while `Enabled` is `false`. |
| `RangeMeters` | `15` | Pickup distance in metres (1 to 30). |
| `MaxHeightMeters` | `3` | Largest height difference in metres (0.5 to 10), so that ammo on a ledge far above or below is left alone. |
| `RespectPickupTiming` | `true` | `true`: load only when the game itself allows a pickup in your current action, or, with `PickWhileDrawn`, in an action that does not use the slinger ammo. `false`: no action is checked, so ammo is loaded at any moment, even during a slinger shot; `PickWhileDrawn` then has no effect. This also goes past the game's own pickup rule. |
| `PickWhileDrawn` | `true` | With `RespectPickupTiming` on: when the game would refuse a pickup, still load in any action (attacks, dodges, jumps, landings, taking damage), except while firing the slinger, on the clutch claw, using the capture net or during the game's own pickup. This goes past the game's own pickup rule. `false`: the game's own rule, so nothing is loaded during an attack, a dodge or on the clutch claw. |
| `KeyMayChangeType` | `true` | The pickup key may load a different ammo type; the ammo in the slinger is dropped at your feet, as with a manual pickup. |
| `AutoMayChangeType` | `false` | `true`: automatic pickup may also load a different type while shots are left (the ammo in the slinger is dropped at your feet). Never from a pile, and not while a pile you dropped earlier is still on the ground. |
| `AutoOverflow` | `true` | Automatic pickup of ammo of the loaded type that does not all fit. `true`: take it like a manual pickup (the rest is dropped as a pile) while no pile you dropped earlier is still on the ground. `false`: take only ammo that fits completely. |
| `ScanSeconds` | `0.25` | Seconds between two automatic searches (0.05 to 5). |
| `MinSecondsBetweenPickups` | `0.5` | Shortest time in seconds between two pickups by the mod (0.1 to 10). |
| `SettleSeconds` | `3` | Seconds to wait after a stage change before the mod does anything (0.5 to 30). |
| `ShowToggleMessage` | `true` | Chat line when automatic pickup is switched on or off, and when the mod cannot start. |
| `Language` | `"en"` | Language of the chat lines: `"en"` English, `"ja"` Japanese. |
| `WriteLog` | `false` | Write the mod's own log in `nativePC\plugins\CSharp\SlingerAutoLoad\logs\` (one new file per game start; old files are not deleted). `false`: no log file or folder is created. |
| `LogNearbyOnKey` | `false` | With `WriteLog` on: each press of `PickupKey` writes every ammo object within 10 m (at least `RangeMeters`) to the log. |
| `FieldStages` | `[101, 102, 103, 104, 105, 106, 107, 108, 109, 201, 202, 203, 403, 405, 409, 412, 413, 415, 416, 417]` | Stage numbers where the mod may act: the regions, the Guiding Lands, the arenas and the special stages. |
| `SkipTypes` | `[]` | Ammo type numbers that are never picked up, by the key or automatically. |
| `PickOtherTypes` | `true` | Whether ammo types that are not in the list of type numbers above are picked up. |

## Settings menu (F5)

- Press `F5` in the game to open the settings menu. It is built into this mod, so there is nothing else to download.
- The menu lists all SharpPluginLoader mods you have installed. Most mods by LoneWolfYamamoto can be switched on and off and set up there while you play.
- With several of these mods installed, there is still only one menu.
- The menu starts in English and can be switched to Japanese. The language also applies to the settings screens of the mods. Its key (`MenuKey`), its language and the values you change are kept in `nativePC\plugins\CSharp\ModMenuSettings\ModMenuSettings.json`. Mods with a settings screen of their own keep their settings in their own json file.
- A value you changed in the menu is used again at the next start, even if you edit the mod's config file. To change it, use the menu again, or delete `ModMenuSettings.json` while the game is closed.

## Multiplayer

- The mod works in multiplayer too, and it gives you an advantage over a manual pickup because there is no pickup animation. It does not check who dropped the ammo, so it can also take ammo that teammates dropped, or ammo a monster dropped after a teammate's attack. A teammate may then find that ammo gone.
- After the quest goal is reached or the quest fails, it goes on, by itself and with the key, until the countdown is over, alone and online. If you stay in the same area after the quest, it starts again about 3 seconds after the area has loaded.

## Known issues

- The keys are read also while you type in the chat.
- The only change to your save data is the same as with a manual pickup: the game records that you have obtained that ammo type.

## Works well with

- **SnsBurstFirst** (the slinger starts in Slinger Burst mode when you draw Sword & Shield): Slinger Burst is ready as soon as you draw, and this mod loads the ammo lying nearby even during attacks and dodges, so you spend less effort both on switching the mode and on picking up ammo.
- **PickupAll** (picks up gathering points and items on the ground automatically): PickupAll leaves slinger ammo to this mod. With both installed, gathering points, items on the ground and slinger ammo are all picked up automatically.

## Uninstallation

Close the game and delete the folder `nativePC\plugins\CSharp\SlingerAutoLoad`. When you have removed all mods by LoneWolfYamamoto, you can delete the folder `ModMenuSettings` too.

## Disclaimer

- This is an unofficial mod. It is not affiliated with Capcom or Nexus Mods. Monster Hunter is a trademark of Capcom Co., Ltd.
- The mod reads and writes values in the game's memory while the game runs. Back up your save data and use it at your own risk.
- The software is provided "as is", without warranty of any kind (see `LICENSE`). The author is not responsible for any damage resulting from its use.

## Credits

- SharpPluginLoader by Fexty (MIT License): https://github.com/Fexty12573/SharpPluginLoader

## Building from source

1. Install the .NET 8 SDK.
2. Copy `SharpPluginLoader.Core.dll` from `<game>\nativePC\plugins\CSharp\Loader\` into a folder named `ref` next to `SlingerAutoLoad.csproj` (or pass the folder with `-p:SplRefDir=<folder>/`).
3. Run `dotnet build -c Release`. The plugin is written to `bin\Release\net8.0\SlingerAutoLoad.dll`.

## License

MIT License, Copyright (c) 2026 LoneWolfYamamoto. See `LICENSE` (`LICENSE.txt` in the zip).

Source: https://github.com/LoneWolfYamamoto/SlingerAutoLoad

## 日本語

**スリンガー弾の自動装填**

近くに落ちているスリンガーの弾を、拾うモーションなしで自動で込めます。F11 で自動拾いのオン/オフ、Insert で近くの弾を 1 つ拾います。

### 概要

- 近くに落ちているスリンガーの弾を、拾うモーションなしでスリンガーに込めます。入手メッセージと装填音は、手で拾ったときと同じく出ます。
- 自動拾いは初期設定でオンです。0.25 秒ごとに 15 m 以内、上下 3 m 以内の弾を探し、いま込めている弾と同じ種類でまだ入るときか、スリンガーが空のときだけ拾います。入りきらない分は、手で拾うときと同じく足元に落とします。
- 初期設定では、攻撃、回避、ジャンプ、着地、被弾の最中でも込めます（`PickWhileDrawn`）。スリンガーを撃っている間、クラッチクローの間、捕獲用ネットを使う間は込めません。
- 動くのは自分のハンターだけで、クエスト中と探索中だけです。アステラ、セリエナ、マイハウス、訓練所では何もしません。

### 使い方

- `F11`：自動拾いのオン/オフ。チャットに状態が出て、設定ファイルに保存されるので、次に起動したときもそのままです。
- `Insert`：範囲内の弾を 1 つ込めます。自動拾いがオフでも使えます。手で拾うときと同じく別の種類にも入れ替え、込めていた弾は足元に落ちます。
- キーは `ToggleKey`（初期値 `"F11"`）と `PickupKey`（初期値 `"Insert"`）で変えられます。`""` にするとキーなしです。
- `F5` の設定メニュー：ゲームの途中で、自動拾いのオン/オフ、拾う距離（`RangeMeters`）、高さの差（`MaxHeightMeters`）、拾う弾の種類を変えられます。変えた設定は、この MOD の設定ファイルに保存されます。

### 主な設定

- `RangeMeters`（初期値 `15`）：拾う距離（m）。1〜30 で決めます。
- `MaxHeightMeters`（初期値 `3`）：上下の高さの差の上限（m）で、0.5〜10 で決めます。高い段の上や下にある弾を拾わないためのものです。
- `PickWhileDrawn`（初期値 `true`）：攻撃中や回避中にも込めるかどうか。`false` にするとゲーム本来のルールどおりになり、攻撃中、回避中、クラッチクロー中は込めません。
- `AutoMayChangeType`（初期値 `false`）：`true` にすると、自動拾いでも別の種類の弾に入れ替えます。込めていた弾は足元に落ちます。
- `SkipTypes`（初期値 `[]`）：拾わない弾の種類を番号で書きます。番号の一覧は上の英語の Settings にあります。
- `Language`（初期値 `"en"`）：チャットに出す言語。`"ja"` で日本語になります。

全設定は上の英語の Settings の表にあります。

### マルチプレイ

- マルチプレイでも動き、モーションがない分、手で拾うより有利になります。誰が落とした弾かは見分けないため、仲間が落とした弾や、仲間の攻撃でモンスターが落とした弾も拾うことがあります。その場合、仲間が拾いに行っても弾がないことがあります。
- クエストの目標を達成したあとや失敗したあとも、カウントダウンが終わるまで、自動でもキーでも込めます。ソロでもオンラインでも同じです。クエストのあと同じ場所の探索に残ったときは、読み込みが終わって約 3 秒で、また込め始めます。

### 注意点

- キーはチャット入力中も反応します。
- セーブデータに残る変化は、手で拾ったときと同じく、その種類の弾を入手したという記録だけです。

### おすすめの組み合わせ

- SnsBurstFirst（片手剣を抜刀するとスリンガーを強化撃ちにする MOD）：抜刀すると強化撃ちになり、撃つ弾は、近くに落ちている分をこの MOD が攻撃や回避の最中でも込めます。切り替えと弾拾いの手間がどちらも減ります。
- PickupAll（採取ポイントや落とし物を自動で拾う MOD）：PickupAll はスリンガーの弾を拾わず、この MOD に任せます。両方入れると、採取物や落とし物とスリンガーの弾を、どちらも自動で拾えます。

### クレジット

- SharpPluginLoader（Fexty、MIT License）：https://github.com/Fexty12573/SharpPluginLoader

### 必要なもの

- Monster Hunter: World: Iceborne（PC / Steam）ver. 15.23（build 421810）
- SharpPluginLoader 2.0.0（https://github.com/Fexty12573/SharpPluginLoader）と .NET 8 ランタイム。ほかの版では一部の機能が止まることがあります。

### 導入

- SharpPluginLoader 2.0.0 を先に導入します。
- zip をゲームフォルダ（`MonsterHunterWorld.exe` のある場所）に展開し、`nativePC\plugins\CSharp\SlingerAutoLoad\SlingerAutoLoad.dll` の位置に置かれるようにします。
- 設定ファイル `nativePC\plugins\CSharp\SlingerAutoLoad\SlingerAutoLoad.json` は初回起動時に作られます。編集はゲームを閉じてから行ってください。

### 設定メニュー（F5）

- ゲーム中に `F5` を押すと、設定メニューが開きます。この MOD に入っているので、ほかに導入するものはありません。
- メニューには、導入している SharpPluginLoader の MOD がすべて並びます。LoneWolfYamamoto の MOD は、ほとんどがゲーム中にオン/オフと設定を変えられます。
- この作者の MOD を複数入れていても、メニューは 1 つだけです。
- 初めは英語で、画面の上で日本語に切り替えられます。各 MOD の設定画面も同じ言語になります。メニューのキー（`MenuKey`）、言語、変えた値は `nativePC\plugins\CSharp\ModMenuSettings\ModMenuSettings.json` に残ります。自分の設定画面を持つ MOD の設定は、その MOD の json に残ります。
- メニューで変えた値は、MOD の設定ファイルを書き換えても、次の起動でまた使われます。変えるときはメニューで変え直すか、ゲームを閉じて `ModMenuSettings.json` を削除してください。

### 削除

- ゲームを閉じて `nativePC\plugins\CSharp\SlingerAutoLoad` フォルダを削除します。
- この作者の MOD をすべて削除したら、`ModMenuSettings` フォルダも削除できます。

### 注意

- 非公式の MOD です。Capcom および Nexus Mods とは関係ありません。Monster Hunter は株式会社カプコンの商標です。
- ゲームの実行中にメモリ上の値を読み書きします。セーブデータのバックアップを取り、自己責任でお使いください。
- 無保証です。使用によって生じた損害について、作者は責任を負いません。

### ライセンス

- MIT License（Copyright (c) 2026 LoneWolfYamamoto）。ソース：https://github.com/LoneWolfYamamoto/SlingerAutoLoad
