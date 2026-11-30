Option Explicit

Dim shell, file_system, root, executable
Set shell = CreateObject("WScript.Shell")
Set file_system = CreateObject("Scripting.FileSystemObject")

root = file_system.GetParentFolderName(WScript.ScriptFullName)
executable = root & "\src\HomeInventory.Desktop\bin\Debug\net10.0-windows\HomeInventory.Desktop.exe"

If Not file_system.FileExists(executable) Then
    MsgBox "No se encontró el ejecutable. Ejecuta ejecutar_escritorio.bat una vez para compilarlo.", vbCritical, "Inventario del Hogar"
    WScript.Quit 1
End If

shell.Run """" & executable & """", 1, False
