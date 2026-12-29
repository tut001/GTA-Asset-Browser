-- Stop bridge for this Max session and optionally remove its startup copy.
(
    global ThorAL_StopBridge
    if ThorAL_StopBridge != undefined do ThorAL_StopBridge()
    local startup = (dotNetClass "System.IO.Path").Combine (getDir #userStartupScripts) "ThorAssetLibrary_MaxBridge.ms"
    if doesFileExist startup do
    (
        if queryBox "Remove the automatic Asset Library integration from 3ds Max startup?" title:"Thor's Asset Library" do deleteFile startup
    )
)
