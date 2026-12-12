' scrcpy one-click mirror, no console window.
' Double-click this file. Fix the arguments below if you want another preset.
'
' Current preset: 1280p / H.265 hardware encoder / UHID keyboard+mouse / keep awake
' Default MOD key is Alt (Alt+h = Home, Alt+b = Back, Alt+f = fullscreen).

Set fso = CreateObject("Scripting.FileSystemObject")
dir = fso.GetParentFolderName(WScript.ScriptFullName)

cmd = "cmd /c cd /d """ & dir & """ && scrcpy.exe " & _
      "--max-size=1280 --max-fps=60 --video-codec=h265 --video-bit-rate=8M " & _
      "--keyboard=uhid --mouse=uhid --stay-awake"

' 0 = hidden window
CreateObject("Wscript.Shell").Run cmd, 0, false
