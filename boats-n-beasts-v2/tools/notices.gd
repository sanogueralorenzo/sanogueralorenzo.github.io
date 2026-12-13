extends SceneTree

func _initialize():
    var file := FileAccess.open(OS.get_cmdline_user_args()[0], FileAccess.WRITE)
    if not file:
        quit(1)
        return
    file.store_line("Godot Engine and GodotSharp " + Engine.get_version_info().string)
    file.store_line(Engine.get_license_text())
    for component in Engine.get_copyright_info():
        file.store_line("\n" + component.name)
        for part in component.parts:
            file.store_line("\n".join(part.files))
            file.store_line("\n".join(part.copyright))
            file.store_line(part.license)
    var licenses := Engine.get_license_info()
    for title in licenses:
        file.store_line("\n" + title + "\n")
        file.store_line(licenses[title])
    file.close()
    quit()
