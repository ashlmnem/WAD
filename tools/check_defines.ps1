$proj = Get-Content 'Assembly-CSharp.csproj' -Raw
if ($proj -match '<DefineConstants>[^<]+</DefineConstants>') {
  'MAIN: ' + ($proj -split "`n" | Select-String 'DefineConstants').ToString()
} else { 'MAIN: no DefineConstants' }
$ep = Get-Content 'Assembly-CSharp-Editor.csproj' -Raw
if ($ep -match '<DefineConstants>[^<]+</DefineConstants>') {
  'EDITOR: ' + ($ep -split "`n" | Select-String 'DefineConstants').ToString()
} else { 'EDITOR: no DefineConstants' }
$proj -split "`n" | Select-String 'ButtonEditor|CustomEditor'
