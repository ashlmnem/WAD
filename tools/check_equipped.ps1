$f = 'Assets/Scripts/WAD/Weapons/WeaponController.cs'
Select-String -Path $f -Pattern 'isEquipped','SetEquipped','public bool Is' |
  ForEach-Object { '{0}: {1}' -f $_.LineNumber, $_.Line.Trim() }
