Konno EX 地形デバッグ専用版
対象 Konnno-souta/SLG  Unity 6000.3.9f1・URP。BattleGrid、SpectatorCameraを参照します。

1. Unityを閉じ、ZIPから展開したEXCaveDebugフォルダをSLGのAssets/Konno直下にコピーしてからUnityを開きます。
2. Tools → SLG → Konno EXデバッグを開く
   または Assets/Konno/EXCaveDebug/EXCaveDebug.unity をダブルクリック。
3. PlayしてGameビューで確認。地形は再生時に読み込まれます。Build Settingsへの追加は不要です。

初期面はEX-1。左上から3面を変更できます。
青と赤は登録した配置を示す確認用の円柱です。配置異常（通行不可や重複など）は黄色です。
「通行可能マス」はBattleGridで移動できる場所のみ表示。廃線跡の仮道は背景扱いです。
「反対側を見る」で出口側から確認できます。「手前の壁を隠す」を外すと四方の崖を表示します。
F5の自由視点は既存のSpectatorCameraを使用します。WASD、右ドラッグ、Space/Shiftで操作し、再度F5で戻ります。
F5が効かないときは Tools → SLG → スペクターモード(F5)を自動で使う を有効にし再生し直してください。
再生していないときのSceneビューにマップは生成されません。

このパッケージ単体でSLGに追加可能です。前回の戦闘用パッケージの登録・削除は不要です。
通常面のCSV、Stagekari、Main、Resources/Stagesは変更しません。既に登録したCSVはそのままです。
戦闘・AI・セーブ機能は動作しません。削除時は再生を止め他シーンに移り、Assets/Konno/EXCaveDebugフォルダを削除してください。
