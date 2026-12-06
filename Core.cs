using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Diagnostics;
#if !NET8
using System.Web.Script.Serialization;
using Microsoft.Win32;
#endif
namespace SlicerProfiles {
public static class Json {
 public static Dictionary<string,object> Read(string path) { return Parse(File.ReadAllText(path, Encoding.UTF8)); }
 public static Dictionary<string,object> Parse(string text) {
#if NET8
 using (var doc=System.Text.Json.JsonDocument.Parse(text)) return (Dictionary<string,object>)Convert(doc.RootElement);
#else
 return new JavaScriptSerializer { MaxJsonLength=int.MaxValue, RecursionLimit=200 }.Deserialize<Dictionary<string,object>>(text);
#endif
 }
#if NET8
 static object Convert(System.Text.Json.JsonElement x) {
 switch(x.ValueKind) { case System.Text.Json.JsonValueKind.Object: return x.EnumerateObject().ToDictionary(p=>p.Name,p=>Convert(p.Value)); case System.Text.Json.JsonValueKind.Array: return x.EnumerateArray().Select(Convert).ToArray(); case System.Text.Json.JsonValueKind.String: return x.GetString(); case System.Text.Json.JsonValueKind.True:return true;case System.Text.Json.JsonValueKind.False:return false;case System.Text.Json.JsonValueKind.Number:return x.GetDouble();default:return null; }
 }
#endif
 public static string Write(object data) {
#if NET8
 return System.Text.Json.JsonSerializer.Serialize(data,new System.Text.Json.JsonSerializerOptions{WriteIndented=true,IncludeFields=true});
#else
 return new JavaScriptSerializer { MaxJsonLength=int.MaxValue, RecursionLimit=200 }.Serialize(data);
#endif
 }
 public static Dictionary<string,object> Clone(Dictionary<string,object> d) { return Parse(Write(d)); }
 public static string S(Dictionary<string,object>d,string key,string def="") { object v; return d.TryGetValue(key,out v)&&v!=null?ConvertString(v):def; }
 static string ConvertString(object v) { return System.Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture); }
 public static string[] A(Dictionary<string,object>d,string key) { object v; if(!d.TryGetValue(key,out v)||v==null)return new string[0]; if(v is string)return new[]{(string)v}; var e=v as IEnumerable; return e==null?new[]{ConvertString(v)}:e.Cast<object>().Select(ConvertString).ToArray(); }
}
public class Preset {
 public string Name,Type,Path,Origin,Account;
 public Dictionary<string,object> Data;
 public string Key {get{return Type+"|"+Name;}}
 public bool User {get{return Origin=="User";}}
 public bool Selectable {get{return Json.S(Data,"instantiation")!="false";}}
 public override string ToString(){return Name;}
}
public class Catalog {
 public string Root,Account;
 public Dictionary<string,Preset> Primary=new Dictionary<string,Preset>(StringComparer.Ordinal);
 public Dictionary<string,Preset> Pool=new Dictionary<string,Preset>(StringComparer.Ordinal);
 public Dictionary<string,Dictionary<string,object>> Cache=new Dictionary<string,Dictionary<string,object>>();
 public HashSet<string> Used=new HashSet<string>(StringComparer.Ordinal);
 public List<string> Warnings=new List<string>();
 public static readonly string[] Types={"machine","process","filament"};
 public static List<Preset> Scan(string root,string origin,string account,List<string>warnings) {
 var list=new List<Preset>(); if(!Directory.Exists(root))return list;
 IEnumerable<string> files; try{files=Directory.GetFiles(root,"*.json",SearchOption.AllDirectories);}catch(Exception e){warnings.Add(root+": "+e.Message);return list;}
 foreach(var file in files.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)) {
 var norm=file.Replace('\\','/'); string kind=Types.FirstOrDefault(t=>norm.IndexOf("/"+t+"/",StringComparison.OrdinalIgnoreCase)>=0); if(kind==null)continue;
 try { var d=Json.Read(file); string type=Json.S(d,"type",kind),name=Json.S(d,"name"); if(type!=kind)continue;if(origin=="User")name=System.IO.Path.GetFileNameWithoutExtension(file);if(string.IsNullOrWhiteSpace(name))continue;d["name"]=name;
 if(type=="machine"&&!d.ContainsKey("inherits")&&!d.ContainsKey("printer_model")&&!d.ContainsKey("nozzle_diameter"))continue;
 list.Add(new Preset{Name=name,Type=kind,Path=file,Origin=origin,Account=account,Data=d});
 }catch(Exception e){warnings.Add(file+": "+e.Message);}
 }return list;
 }
 public static string[] Accounts(string root) { string p=System.IO.Path.Combine(root,"user");return Directory.Exists(p)?Directory.GetDirectories(p).Select(System.IO.Path.GetFileName).Where(x=>!x.StartsWith(".")).OrderBy(x=>x).ToArray():new string[0]; }
 public static Catalog Load(string root,string account,IEnumerable<string>libraries,IEnumerable<string>fallbacks) {
 var c=new Catalog{Root=root,Account=account};
 foreach(var dir in fallbacks.Distinct(StringComparer.OrdinalIgnoreCase))foreach(var p in Scan(dir,"Dependency","",c.Warnings))c.Pool[p.Key]=p;
 foreach(var dir in libraries.Distinct(StringComparer.OrdinalIgnoreCase))foreach(var p in Scan(dir,"System","",c.Warnings)){c.Pool[p.Key]=p;c.Primary[p.Key]=p;}
 foreach(var p in Scan(System.IO.Path.Combine(root,"user",account),"User",account,c.Warnings)){c.Pool[p.Key]=p;c.Primary[p.Key]=p;}
 // Older preset names are valid dependency aliases, not extra selectable presets.
 foreach(var p in c.Pool.Values.ToArray())foreach(var alias in Json.A(p.Data,"renamed_from")){var k=p.Type+"|"+alias;if(!c.Pool.ContainsKey(k))c.Pool[k]=p;}
 foreach(var file in Directory.Exists(root)?Directory.GetFiles(root,"*.conf"):new string[0]){
 try { var config=Json.Read(file);object raw;if(config.TryGetValue("presets",out raw))foreach(var str in Strings(raw))foreach(var t in Types)if(c.Primary.ContainsKey(t+"|"+str))c.Used.Add(t+"|"+str);
 if(config.TryGetValue("models",out raw)&&raw is IEnumerable){
 foreach(var item in (IEnumerable)raw){var model=item as Dictionary<string,object>;if(model==null)continue;string modelName=Json.S(model,"model");string variants=Json.S(model,"nozzle_diameter");
 foreach(var machine in c.Primary.Values.Where(p=>p.Type=="machine"&&p.Selectable))try{var md=c.Resolve(machine);if(Json.S(md,"printer_model")==modelName&&(variants==""||Json.A(md,"nozzle_diameter").Any(v=>variants.Split(';',',').Select(n=>n.Trim(' ','"')).Contains(v))))c.Used.Add(machine.Key);}catch{}
 }}
 // Enabled model variants from the setup wizard, where available.
 if(config.TryGetValue("vendors",out raw)) {
 var keys=new HashSet<string>(Keys(raw),StringComparer.Ordinal);
 foreach(var p in c.Primary.Values.Where(p=>p.Type=="machine"&&p.Selectable))try{if(keys.Contains(Json.S(c.Resolve(p),"printer_model")))c.Used.Add(p.Key);}catch{}
 }
 }catch(Exception e){c.Warnings.Add(file+": "+e.Message);}
 }return c;
 }
 static IEnumerable<string> Strings(object o){if(o is string){yield return (string)o;yield break;}var d=o as Dictionary<string,object>;if(d!=null){foreach(var v in d.Values)foreach(var x in Strings(v))yield return x;yield break;}var a=o as IEnumerable;if(a!=null)foreach(var v in a)foreach(var x in Strings(v))yield return x;}
 static IEnumerable<string> Keys(object o){var d=o as Dictionary<string,object>;if(d==null)yield break;foreach(var kv in d){yield return kv.Key;foreach(var x in Keys(kv.Value))yield return x;}}
 public Dictionary<string,object> Resolve(Preset p){return ResolveInner(p,new HashSet<string>());}
 Dictionary<string,object> ResolveInner(Preset p,HashSet<string>trail){
 Dictionary<string,object>cached;if(Cache.TryGetValue(p.Key,out cached))return Json.Clone(cached);
 if(!trail.Add(p.Key))throw new InvalidDataException("Circular inheritance: "+p.Name);
 var d=new Dictionary<string,object>(); string parent=Json.S(p.Data,"inherits");Preset basePreset;
 if(parent!=""){if(!Pool.TryGetValue(p.Type+"|"+parent,out basePreset))throw new InvalidDataException("Missing parent '"+parent+"' for '"+p.Name+"'.");d=ResolveInner(basePreset,trail);}
 foreach(var kv in p.Data)d[kv.Key]=kv.Value;d["inherits"]="";trail.Remove(p.Key);Cache[p.Key]=Json.Clone(d);return d;
 }
 public IEnumerable<string> Ancestry(Preset p){var seen=new HashSet<string>();while(p!=null&&seen.Add(p.Key)){yield return p.Name;string par=Json.S(p.Data,"inherits");Preset next;p=Pool.TryGetValue(p.Type+"|"+par,out next)?next:null;}}
 public bool? Related(Preset child,Preset machine){
 var d=Resolve(child);var names=new HashSet<string>(Ancestry(machine));var explicitNames=Json.A(d,"compatible_printers");if(explicitNames.Length>0)return explicitNames.Any(names.Contains);
 string cond=Json.S(d,"compatible_printers_condition");if(string.IsNullOrWhiteSpace(cond))return true;
 // Only assert relationships for a simple equality, never execute a slicer expression.
 var match=Regex.Match(cond,"^\\s*printer_model\\s*==\\s*\"([^\"]+)\"\\s*$");
 if(match.Success)return Json.S(Resolve(machine),"printer_model")==match.Groups[1].Value;
 return null;
 }
 public List<Preset> RelevantMachines(){
 var result=Primary.Values.Where(p=>p.Type=="machine"&&p.Selectable&&(p.User||Used.Contains(p.Key))).ToDictionary(p=>p.Key,p=>p);
 foreach(var p in Primary.Values.Where(p=>p.User)){
 if(p.Type=="machine"){foreach(var name in Ancestry(p).Skip(1)){Preset parent;if(Primary.TryGetValue("machine|"+name,out parent)&&parent.Selectable){result[parent.Key]=parent;break;}}}
 else try{foreach(var n in Json.A(Resolve(p),"compatible_printers")){Preset m;if(Primary.TryGetValue("machine|"+n,out m)&&m.Selectable)result[m.Key]=m;}}catch{}
 }
 return result.Values.OrderBy(p=>p.Name).ToList();
 }
}
public static class Discovery {
 public static List<string> Installs(){var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
#if !NET8
 foreach(var hive in new[]{Registry.CurrentUser,Registry.LocalMachine})foreach(var sub in new[]{@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"})try{using(var key=hive.OpenSubKey(sub)){if(key==null)continue;foreach(var name in key.GetSubKeyNames())using(var app=key.OpenSubKey(name)){if(app==null)continue;var display=app.GetValue("DisplayName","").ToString();if(!Regex.IsMatch(display,"flash.?studio|flashforge|orca.?slicer",RegexOptions.IgnoreCase))continue;string path=app.GetValue("InstallLocation","").ToString();if(Directory.Exists(path))dirs.Add(path);string icon=app.GetValue("DisplayIcon","").ToString();icon=Regex.Replace(icon,",\\d+$","").Trim('"');if(File.Exists(icon))dirs.Add(Path.GetDirectoryName(icon));}}}catch{}
#endif
 foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs"),AppDomain.CurrentDomain.BaseDirectory}){
 if(!Directory.Exists(root))continue;try{foreach(var dir in Directory.GetDirectories(root).Where(d=>Regex.IsMatch(Path.GetFileName(d),"flash|orca",RegexOptions.IgnoreCase))){dirs.Add(dir);foreach(var sub in Directory.GetDirectories(dir))dirs.Add(sub);}}catch{}
 }
 foreach(var proc in Process.GetProcesses())try{if(Regex.IsMatch(proc.ProcessName,"flash.?studio|orca.?slicer|orca.flashforge",RegexOptions.IgnoreCase))dirs.Add(Path.GetDirectoryName(proc.MainModule.FileName));}catch{}finally{proc.Dispose();}
 return dirs.Where(Directory.Exists).OrderBy(x=>x).ToList();
 }
 public static List<string> Roots(bool flash,IEnumerable<string>installs){var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)})if(Directory.Exists(root))foreach(var dir in Directory.GetDirectories(root)){bool match=Regex.IsMatch(Path.GetFileName(dir),flash?"flash.*studio|orca.*flashforge":"^OrcaSlicer$",RegexOptions.IgnoreCase);if(match&&(Directory.Exists(Path.Combine(dir,"user"))||Directory.Exists(Path.Combine(dir,"system"))))result.Add(dir);}
 foreach(var dir in installs.Where(p=>Regex.IsMatch(p,flash?"flash":"orca.?slicer",RegexOptions.IgnoreCase)))foreach(var name in new[]{"data_dir","data"}){string p=Path.Combine(dir,name);if(Directory.Exists(Path.Combine(p,"user")))result.Add(p);}
 return result.OrderBy(x=>x).ToList();
 }
 public static string[] Libraries(string root,IEnumerable<string>installs,bool flash){return installs.Where(p=>Regex.IsMatch(p,flash?"flash":"orca.?slicer",RegexOptions.IgnoreCase)).Select(p=>Path.Combine(p,"resources","profiles")).Concat(new[]{Path.Combine(root,"ota"),Path.Combine(root,"system")}).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}
 public static void CheckClosed(){var names=new List<string>();foreach(var p in Process.GetProcesses())try{if(Regex.IsMatch(p.ProcessName,"^(orca[- ]?slicer|orca[- ]flashforge|flash.?studio.*)$",RegexOptions.IgnoreCase))names.Add(p.ProcessName);}catch{}finally{p.Dispose();}if(names.Count>0)throw new IOException("Close both slicers first, then try again. Running: "+string.Join(", ",names.Distinct()));}
}
public class Change { public string Path;public byte[] Data; public string Description; public string Expected; }
public class Transfer {public Preset Source;public string Name,Action,Path;public Dictionary<string,object> Data;public List<string> Warnings=new List<string>();}
public static class Planner {
 public static string Hash(byte[] bytes){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
 public static string SafeName(string name){string safe=Regex.Replace(name,"[<>:\"/\\\\|?*\\x00-\\x1f]","_").TrimEnd('.',' ');if(string.IsNullOrWhiteSpace(safe))safe="Imported preset";if(Regex.IsMatch(safe,@"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])($|\.)",RegexOptions.IgnoreCase))safe="_"+safe;if(safe.Length>120)safe=safe.Substring(0,105)+"_"+Hash(Encoding.UTF8.GetBytes(name)).Substring(0,10);return safe;}
 public static string FileName(string name){return SafeName(name)+".json";}

 public static string State(string path){return File.Exists(path)?Hash(File.ReadAllBytes(path)):"absent";}
 public static List<Transfer> Prepare(Catalog src,Catalog dst,IEnumerable<Preset>selected,Dictionary<string,string>actions){
 var result=new List<Transfer>();var occupied=new HashSet<string>(dst.Pool.Keys,StringComparer.Ordinal);var map=new Dictionary<string,string>();
 foreach(var p in selected.OrderBy(p=>p.Type).ThenBy(p=>p.Name)){
 string action; if(!actions.TryGetValue(p.Key,out action))action="Keep both";if(action=="Skip")continue;
 var data=src.Resolve(p);Preset existing;dst.Primary.TryGetValue(p.Key,out existing);
 string name=SafeName(p.Name);string path=null;
 if(existing!=null&&existing.User&&action=="Replace user")path=existing.Path;
 else if(occupied.Contains(p.Type+"|"+name)){
 name=SafeName(p.Name+" [Flash Studio]");int i=2;while(occupied.Contains(p.Type+"|"+name)){name=SafeName(p.Name+" [Flash Studio "+i+++"]");}
 }
 occupied.Add(p.Type+"|"+name);map[p.Key]=name;
 if(path==null)path=Path.Combine(dst.Root,"user",dst.Account,p.Type,FileName(name));
 if(!Regex.IsMatch(Json.S(data,"version"),@"^\d+\.\d+\.\d+(\.\d+)?([+-].*)?$"))data["version"]="2.0.0.0";
 data["name"]=name;data["type"]=p.Type;data["from"]="User";data["instantiation"]="true";data["inherits"]="";
 foreach(var k in new[]{"setting_id","base_id","user_id","sync_info","update_time"})data.Remove(k);
 if(p.Type=="machine")data["printer_settings_id"]=name;
 if(p.Type=="process")data["print_settings_id"]=name;
 if(p.Type=="filament"){data["filament_settings_id"]=new[]{name};if(Json.S(data,"filament_id")=="")data["filament_id"]="F"+Hash(Encoding.UTF8.GetBytes(name)).Substring(0,7);}
 result.Add(new Transfer{Source=p,Name=name,Action=File.Exists(path)?"Replace user preset":"Add user preset",Path=path,Data=data});
 }
 foreach(var item in result){var d=item.Data;
 RewriteArray(d,"compatible_printers","machine",map);RewriteArray(d,"default_filament_profile","filament",map);RewriteString(d,"default_print_profile","process",map);
 string cond=Json.S(d,"compatible_printers_condition");foreach(var kv in map.Where(kv=>kv.Key.StartsWith("machine|")))cond=cond.Replace("\""+kv.Key.Substring(8)+"\"","\""+kv.Value+"\"");if(d.ContainsKey("compatible_printers_condition"))d["compatible_printers_condition"]=cond;
 foreach(var printer in Json.A(d,"compatible_printers"))if(!dst.Pool.ContainsKey("machine|"+printer)&&!result.Any(t=>t.Source.Type=="machine"&&t.Name==printer))item.Warnings.Add("Printer '"+printer+"' is not in this copy or Orca. Select its printer preset too.");
 if(item.Source.Type=="machine"){
 if(d.ContainsKey("default_filament_profile")){
 var allDefaults=Json.A(d,"default_filament_profile");var available=allDefaults.Where(n=>dst.Pool.ContainsKey("filament|"+n)||result.Any(t=>t.Source.Type=="filament"&&t.Name==n)).ToArray();
 foreach(var missing in allDefaults.Except(available))item.Warnings.Add("Unavailable default filament omitted: "+missing);
 if(available.Length>0)d["default_filament_profile"]=available;else d.Remove("default_filament_profile");
 }
 var def=Json.S(d,"default_print_profile");if(def!=""&&!dst.Pool.ContainsKey("process|"+def)&&!result.Any(t=>t.Source.Type=="process"&&t.Name==def)){d.Remove("default_print_profile");item.Warnings.Add("Unavailable default print preset omitted: "+def);}
 }
 }return result;
 }
 static void RewriteArray(Dictionary<string,object>d,string field,string type,Dictionary<string,string>map){if(!d.ContainsKey(field))return;d[field]=Json.A(d,field).Select(x=>map.ContainsKey(type+"|"+x)?map[type+"|"+x]:x).ToArray();}
 static void RewriteString(Dictionary<string,object>d,string field,string type,Dictionary<string,string>map){string val=Json.S(d,field);if(map.ContainsKey(type+"|"+val))d[field]=map[type+"|"+val];}
 public static List<Change> Changes(IEnumerable<Transfer> transfers){var list=new List<Change>();foreach(var t in transfers){list.Add(new Change{Path=t.Path,Data=Encoding.UTF8.GetBytes(Json.Write(t.Data)),Description=t.Action+": "+t.Name,Expected=State(t.Path)});string info=Path.ChangeExtension(t.Path,".info");if(File.Exists(info))list.Add(new Change{Path=info,Data=null,Description="Remove stale sync metadata",Expected=State(info)});}return list;}
 public static Transfer ReplaceSystem(Catalog source,Preset from,Catalog orca,Preset target,bool preserveCompatibility){
 if(from.Type!="filament"||target.Type!="filament"||target.User)throw new InvalidOperationException("Select a source filament and a system filament target.");
 if(!Files.Inside(target.Path,Path.Combine(orca.Root,"system")))throw new InvalidOperationException("This definition is in an application folder. Open Orca once to create its system cache, then refresh.");
 var d=source.Resolve(from);var original=orca.Resolve(target);
 d["name"]=target.Name;d["type"]="filament";d["from"]="system";d["inherits"]="";d["instantiation"]="true";
 foreach(var key in new[]{"setting_id","filament_id","version"}){if(original.ContainsKey(key))d[key]=original[key];else d.Remove(key);}
 foreach(var key in new[]{"user_id","base_id","sync_info","update_time"})d.Remove(key);
 d["filament_settings_id"]=new[]{target.Name};
 if(preserveCompatibility)foreach(var key in new[]{"compatible_printers","compatible_printers_condition","compatible_prints","compatible_prints_condition"}){if(original.ContainsKey(key))d[key]=original[key];else d.Remove(key);}
 return new Transfer{Source=from,Name=target.Name,Action="Replace system filament definition",Path=target.Path,Data=d};
 }
}
public static class Files {
 public static bool Inside(string file,string root){string p=Path.GetFullPath(file),r=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;return p.StartsWith(r,StringComparison.OrdinalIgnoreCase);}
 public static List<string> ProfileFiles(string root,bool system){var result=new List<string>();string user=Path.Combine(root,"user");if(Directory.Exists(user))foreach(var a in Directory.GetDirectories(user))foreach(var type in Catalog.Types){string dir=Path.Combine(a,type);if(Directory.Exists(dir))result.AddRange(Directory.GetFiles(dir,"*",SearchOption.AllDirectories));}string s=Path.Combine(root,"system");if(system&&Directory.Exists(s))result.AddRange(Directory.GetFiles(s,"*",SearchOption.AllDirectories));return result;}
 public static List<Change> DeleteChanges(IEnumerable<string>paths){return paths.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).Select(p=>new Change{Path=p,Data=null,Expected=Planner.State(p),Description="Delete "+Path.GetFileName(p)}).ToList();}
}
public class BackupEntry {public string Path,Copy;public bool Existed;}
public class BackupManifest {public string Root,Label,Created,Status;public List<BackupEntry> Entries=new List<BackupEntry>();public List<string> FullScopes=new List<string>();}
public class Backup {
 public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"SlicerProfileManager","Backups");
 public static BackupManifest Read(string dir){var d=Json.Read(Path.Combine(dir,"manifest.json"));
 var m=new BackupManifest{Root=Json.S(d,"Root"),Label=Json.S(d,"Label"),Created=Json.S(d,"Created"),Status=Json.S(d,"Status")};object entries;if(d.TryGetValue("Entries",out entries))foreach(var x in (IEnumerable)entries){var e=(Dictionary<string,object>)x;m.Entries.Add(new BackupEntry{Path=Json.S(e,"Path"),Copy=Json.S(e,"Copy"),Existed=Json.S(e,"Existed").Equals("True",StringComparison.OrdinalIgnoreCase)});}m.FullScopes.AddRange(Json.A(d,"FullScopes"));return m;
 }
 static void Save(string dir,BackupManifest m){File.WriteAllText(Path.Combine(dir,"manifest.json"),Json.Write(m),new UTF8Encoding(false));}
 public static string Apply(string root,string label,List<Change> changes,bool snapshotOnly=false,List<string>fullScopes=null,bool keepBackup=true){
 root=Path.GetFullPath(root);if(changes.Count==0)throw new InvalidOperationException("There are no files to change.");
 foreach(var c in changes){if(!Files.Inside(c.Path,root))throw new InvalidOperationException("Profile path is outside the chosen Orca folder.");if(c.Expected!=null&&c.Expected!=Planner.State(c.Path))throw new IOException("A preset changed since the preview. Refresh and retry: "+c.Path);if(Directory.Exists(c.Path))throw new IOException("A directory occupies a profile filename: "+c.Path);}
 if(snapshotOnly)keepBackup=true;
 string storage=keepBackup?Home:Path.Combine(Path.GetTempPath(),"SlicerProfileManager-transactions");
 string dir=Path.Combine(storage,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));Directory.CreateDirectory(dir);
 var m=new BackupManifest{Root=root,Label=label,Created=DateTime.Now.ToString("s"),Status="Prepared"};if(fullScopes!=null)m.FullScopes=fullScopes;
 for(int i=0;i<changes.Count;i++){var c=changes[i];var e=new BackupEntry{Path=Path.GetFullPath(c.Path),Copy=i.ToString("D6")+".bin",Existed=File.Exists(c.Path)};if(e.Existed)File.Copy(c.Path,Path.Combine(dir,e.Copy));m.Entries.Add(e);}
 Save(dir,m);if(snapshotOnly){m.Status="Snapshot";Save(dir,m);return dir;}
 try{foreach(var c in changes)Write(c.Path,c.Data);m.Status="Applied";Save(dir,m);}
 catch(Exception failure){var errors=new List<string>();foreach(var e in m.Entries)try{Write(e.Path,e.Existed?File.ReadAllBytes(Path.Combine(dir,e.Copy)):null);}catch(Exception ex){errors.Add(ex.Message);}m.Status=errors.Count==0?"Rolled back":"Rollback incomplete";Save(dir,m);throw new IOException("Operation failed. "+m.Status+". Backup: "+dir+"\r\n"+failure.Message+(errors.Count==0?"":"\r\n"+string.Join("\r\n",errors)));}
 if(!keepBackup){Directory.Delete(dir,true);return null;}
 return dir;
 }
 static void Write(string path,byte[]data){if(data==null){if(File.Exists(path))File.Delete(path);return;}Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+".spm-"+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,data);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}
 public static void DeleteSaved(IEnumerable<string> directories){
 var dirs=directories.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 foreach(var dir in dirs){string full=Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);string parent=Path.GetDirectoryName(full);if(!string.Equals(parent,Path.GetFullPath(Home).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Only saved backup directories can be deleted.");if(!Directory.Exists(full))throw new DirectoryNotFoundException(full);}
 foreach(var dir in dirs)Directory.Delete(dir,true);
 }
 public static List<Change> RestorePlan(string dir,string root){var m=Read(dir);if(!string.Equals(Path.GetFullPath(m.Root).TrimEnd('\\','/'),Path.GetFullPath(root).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("This backup belongs to a different Orca folder: "+m.Root);
 var list=new List<Change>();foreach(var e in m.Entries){if(!Files.Inside(e.Path,root))throw new InvalidDataException("Invalid backup target.");string copy=Path.Combine(dir,e.Copy);if(!Files.Inside(copy,dir))throw new InvalidDataException("Invalid backup file.");list.Add(new Change{Path=e.Path,Data=e.Existed?File.ReadAllBytes(copy):null,Expected=Planner.State(e.Path),Description="Restore "+Path.GetFileName(e.Path)});}
 foreach(var scope in m.FullScopes){if(!Files.Inside(scope,root))throw new InvalidDataException("Invalid backup scope.");if(Directory.Exists(scope))foreach(var p in Directory.GetFiles(scope,"*",SearchOption.AllDirectories))if(!list.Any(c=>string.Equals(c.Path,p,StringComparison.OrdinalIgnoreCase)))list.Add(new Change{Path=p,Data=null,Expected=Planner.State(p),Description="Remove file added after snapshot"});}
 return list;
 }
}
}
