// Shim nativo del plugin: exporta VSTPluginMain (lo que busca Equalizer APO) y delega en
// NutzCore.dll, cargado desde la misma carpeta. {STAMP} se reemplaza en cada compilación
// para que una versión nueva pueda cargarse sin reiniciar el servicio de audio.
// {CORFLAGS} y {VT} dependen de la arquitectura: x64 (0x0, int64) o x86 (0x2 = 32BITREQUIRED, int32).

.assembly extern mscorlib { .publickeytoken = (B7 7A 5C 56 19 34 E0 89) .ver 4:0:0:0 }
.assembly NutzVST_{STAMP} { .ver 2:0:0:0 }
.module NutzVST.dll
.corflags {CORFLAGS}

.vtfixup [1] {VT} fromunmanaged at VT_01
.data VT_01 = {VT}(0)

.class public abstract sealed auto ansi NutzShim extends [mscorlib]System.Object
{
  .field private static class [mscorlib]System.Reflection.MethodInfo entry

  .method public static native int VSTPluginMain(native int audioMaster) cil managed
  {
    .vtentry 1 : 1
    .export [1] as VSTPluginMain
    .maxstack 6
    .locals init (class [mscorlib]System.Reflection.MethodInfo mi, object[] args, native int result, string err)

    .try
    {
      ldsfld class [mscorlib]System.Reflection.MethodInfo NutzShim::entry
      stloc.0
      ldloc.0
      brtrue.s HAVE

      call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::GetExecutingAssembly()
      callvirt instance string [mscorlib]System.Reflection.Assembly::get_Location()
      call string [mscorlib]System.IO.Path::GetDirectoryName(string)
      ldstr "NutzCore.dll"
      call string [mscorlib]System.IO.Path::Combine(string, string)
      call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::LoadFile(string)
      ldstr "Nutz.VstPlugin"
      callvirt instance class [mscorlib]System.Type [mscorlib]System.Reflection.Assembly::GetType(string)
      ldstr "Create"
      callvirt instance class [mscorlib]System.Reflection.MethodInfo [mscorlib]System.Type::GetMethod(string)
      dup
      stsfld class [mscorlib]System.Reflection.MethodInfo NutzShim::entry
      stloc.0

    HAVE:
      ldc.i4.1
      newarr [mscorlib]System.Object
      stloc.1
      ldloc.1
      ldc.i4.0
      ldarg.0
      box [mscorlib]System.IntPtr
      stelem.ref
      ldloc.0
      ldnull
      ldloc.1
      callvirt instance object [mscorlib]System.Reflection.MethodBase::Invoke(object, object[])
      unbox.any [mscorlib]System.IntPtr
      stloc.2
      leave.s DONE
    }
    catch [mscorlib]System.Object
    {
      callvirt instance string [mscorlib]System.Object::ToString()
      stloc.3
      .try
      {
        ldc.i4.s 35
        call string [mscorlib]System.Environment::GetFolderPath(valuetype [mscorlib]System.Environment/SpecialFolder)
        ldstr "NutzDSP\\shim.log"
        call string [mscorlib]System.IO.Path::Combine(string, string)
        ldstr "Error del shim: "
        ldloc.3
        ldstr "\r\n"
        call string [mscorlib]System.String::Concat(string, string, string)
        call void [mscorlib]System.IO.File::AppendAllText(string, string)
        leave.s LOGGED
      }
      catch [mscorlib]System.Object
      {
        pop
        leave.s LOGGED
      }
    LOGGED:
      ldc.i4.0
      conv.i
      stloc.2
      leave.s DONE
    }
  DONE:
    ldloc.2
    ret
  }
}
