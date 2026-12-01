using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Reflection;
class P {
  const ulong B=14695981039346656037UL, Pr=1099511628211UL;
  static ulong F(string t){ulong n=B;foreach(char c in t){n=Pr*(n^(byte)(c&0xFF));n=Pr*(n^(byte)(c>>8));}return n;}
  static ulong F(int v){ulong n=B;n=((ulong)(v&0xFF)^n)*Pr;n=(((ulong)(v&0xFF00)>>8)^n)*Pr;n=(((ulong)(v&0xFF0000)>>16)^n)*Pr;return ((ulong)(((uint)v&0xFF000000u)>>24)^n)*Pr;}
  static ulong C(ulong h,ulong v){h^=v;h*=Pr;return h;}
  static ulong Ns(Type t){ulong n=B; if(t.IsNested){n=C(n,Ns(t.DeclaringType));n=C(n,F(t.DeclaringType.Name));} else if(!string.IsNullOrEmpty(t.Namespace)) n=C(n,F(t.Namespace)); return n;}
  static ulong Name(Type t){ foreach(var i in t.GetInterfaces()) if(i.IsGenericType && i.GetGenericTypeDefinition().FullName=="Unity.Entities.TypeHash+ISurrogate`1") return Name(i.GetGenericArguments()[0]);
    ulong h=Ns(t); h=C(h,F(t.Name)); foreach(var a in t.GenericTypeArguments) h=C(h,Name(a)); return h;}
  static bool IsUObj(Type t){for(var x=t;x!=null;x=x.BaseType) if(x.FullName=="UnityEngine.Object") return true; return false;}
  static ulong HT(Type t, Dictionary<Type,ulong> cache, out bool ov){
    var fa=t.CustomAttributes.FirstOrDefault(a=>a.AttributeType.FullName=="Unity.Entities.TypeHash+ForcedHashSurrogateAttribute");
    if(fa!=null){ov=true;return (ulong)fa.ConstructorArguments[0].Value;}
    ov=false; ulong n=Name(t);
    if(IsUObj(t)) return n;
    if(t.IsGenericParameter||t.IsArray||t.IsPointer||t.IsPrimitive||t.IsEnum||t.FullName=="System.Guid") return n;
    foreach(var f in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)){
      if(f.IsStatic) continue; var ft=f.FieldType;
      if(!cache.TryGetValue(ft,out var v)){cache.Add(ft,Name(ft)); v=cache[ft]=HT(ft,cache,out _);} 
      // FieldOffset pseudo-attribute
      if(t.IsExplicitLayout){ try{ var off=f.GetCustomAttributesData().FirstOrDefault(a=>a.AttributeType.Name=="FieldOffsetAttribute"); if(off!=null) n=C(n,(ulong)(int)off.ConstructorArguments[0].Value);}catch{} }
      n=C(n,v);}
    return n;}
  static ulong Stable(Type t){int ver=0; var va=t.CustomAttributes.FirstOrDefault(a=>a.AttributeType.FullName=="Unity.Entities.TypeManager+TypeVersionAttribute"); if(va!=null) ver=(int)va.ConstructorArguments.First(a=>a.ArgumentType.Name=="Int32").Value;
    ulong h=F(ver); ulong n=HT(t,new Dictionary<Type,ulong>(),out bool ov); return ov?n:C(h,n);}
  static void Main(string[] args){
    var targets=args[0].Split(',').Select(ulong.Parse).ToHashSet();
    var dirs=args.Skip(1).ToList(); // first dir = managed (resolver base); each subsequent: scan dlls
    var managed=dirs[0];
    foreach(var scan in dirs){
      foreach(var dll in Directory.GetFiles(scan,"*.dll",SearchOption.AllDirectories)){
        var paths=Directory.GetFiles(managed,"*.dll").Where(p=>Path.GetFileName(p)!=Path.GetFileName(dll)).Concat(Directory.GetFiles("/kl","*.dll",SearchOption.AllDirectories).Where(p=>Path.GetFileName(p)!=Path.GetFileName(dll))).GroupBy(Path.GetFileName).Select(g=>g.First()).Append(dll);
        using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"mscorlib");
        Type[] types; try{var asm=mlc.LoadFromAssemblyPath(dll); try{types=asm.GetTypes();}catch(ReflectionTypeLoadException e){types=e.Types.Where(x=>x!=null).ToArray();}}catch{continue;}
        int cnt=0;
        foreach(var t in types){ if(t.IsGenericTypeDefinition) continue; ulong h; try{h=Stable(t);}catch{continue;} cnt++;
          if(targets.Contains(h)) Console.WriteLine($"MATCH {h} {t.FullName} in {dll}");
          if(Environment.GetEnvironmentVariable("DUMP")!=null && (Environment.GetEnvironmentVariable("DUMP")=="all"||dll.Contains(Environment.GetEnvironmentVariable("DUMP")))) Console.WriteLine($"H {h} {t.FullName} @{dll}"); }
        Console.Error.WriteLine($"{dll}: {cnt}");
      }}
  }}
