武器のモデル(Tripo の FBX)の置き場所です。

1. 武器ごとにフォルダを作り、Tripo から書き出した FBX と .fbm フォルダ(テクスチャ)をそのまま入れる
2. FBX の名前だけ、次のように変える(テクスチャの名前はそのままでよい)
     Sword/Tripo_Weapon_Sword.fbx
     Lance/Tripo_Weapon_Lance.fbx
     Axe/Tripo_Weapon_Axe.fbx
     Shield/Tripo_Weapon_Shield.fbx
     MagicStaff/Tripo_Weapon_MagicStaff.fbx
     Grimoire/Tripo_Weapon_Grimoire.fbx
     Bow/Tripo_Weapon_Bow.fbx
3. Tools > SLG > Meshyモデルを一括でプレハブにする
   → Weapon_Sword などのプレハブができる
4. Tools > SLG > ユニットに武器を持たせる設定をする
   → 武器セット(Assets/Konno/Weapon/WeaponSet.asset)に武器が入り、ユニットのプレハブに武器ホルダーが付く
