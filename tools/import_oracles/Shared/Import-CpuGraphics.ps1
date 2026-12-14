# preserve the exact imported PNG stream as a binary asset. Godot's texture
# importer remaps .png to a GPU resource; .png.bin stays CPU-readable in exports.
# This stage runs after every graphics producer, including copied source art.
foreach ($root in @($destination, (Split-Path $previewDestination -Parent))) {
    [void](Invoke-AssemblySourceHost $assemblySourceHost 'CPU_GRAPHICS' $root)
}
