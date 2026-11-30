$files = Get-ChildItem -Path 'Assets/Scripts' -Filter '*.cs' -Recurse
Select-String -Path $files.FullName -Pattern 'GetOpticAimPoint' |
  ForEach-Object { '{0}:{1}: {2}' -f (Split-Path $_.Path -Leaf), $_.LineNumber, $_.Line.Trim() }
