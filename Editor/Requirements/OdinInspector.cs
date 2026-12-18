// Odin Inspector comes from the Asset Store, so package.json cannot pull it in.
// Without it the assemblies that use Odin are left out, and this one line says why.
#if !ODIN_INSPECTOR_4_1
#error RiseOn.TextEffect needs Odin Inspector. Install it from the Asset Store, or add the ODIN_INSPECTOR_4_1 scripting define for the current platform.
#endif