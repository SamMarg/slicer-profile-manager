#if NET8
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using SlicerProfiles;
class Tests {
 static int assertions;
 static void Assert(bool ok,string text){assertions++;if(!ok)throw new Exception("FAIL: "+text);}
 static void Put(string root,string relative,string json){string p=Path.Combine(root,relative);Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,json);}
 static void Throws(Action a,string text){bool threw=false;try{a();}catch{threw=true;}Assert(threw,text);}
 static Preset P(Catalog c,string type,string name){return c.Primary[type+"|"+name];}
 static void Main(){string home=Path.Combine(Path.GetTempPath(),"spm-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(home);try{Run(home);Console.WriteLine("PASS: "+assertions+" assertions");}finally{Directory.Delete(home,true);}}
 static void Run(string home){
 string src=Path.Combine(home,"FlashStudio"),dst=Path.Combine(home,"Orca");Backup.Home=Path.Combine(home,"Backups");
 Put(src,"system/Flashforge/machine/base.json","{\"type\":\"machine\",\"name\":\"base\",\"instantiation\":\"false\",\"nozzle_diameter\":[\"0.4\"],\"machine_start_gcode\":\"G28\"}");
 Put(src,"system/Flashforge/machine/AD5X.json","{\"type\":\"machine\",\"name\":\"AD5X\",\"inherits\":\"base\",\"instantiation\":\"true\",\"printer_model\":\"Flashforge AD5X\",\"default_filament_profile\":[\"My PLA\"]}");
 Put(src,"system/Flashforge/machine/C5.json","{\"type\":\"machine\",\"name\":\"Creator 5\",\"inherits\":\"base\",\"instantiation\":\"true\",\"printer_model\":\"Creator 5\"}");
 Put(src,"system/Flashforge/machine/AD5X-06.json","{\"type\":\"machine\",\"name\":\"AD5X 0.6\",\"inherits\":\"base\",\"instantiation\":\"true\",\"printer_model\":\"Flashforge AD5X\",\"nozzle_diameter\":[\"0.6\"]}");
 Put(src,"system/Flashforge/filament/ABS.json","{\"type\":\"filament\",\"name\":\"Flashforge ABS\",\"inherits\":\"Generic ABS @System\",\"instantiation\":\"true\"}");
 Put(src,"user/default/machine/My AD5X.json","{\"type\":\"machine\",\"name\":\"My AD5X\",\"inherits\":\"AD5X\",\"machine_start_gcode\":\"G28 X Y\"}");
 Put(src,"user/default/filament/My PLA.json","{\"type\":\"filament\",\"name\":\"My PLA\",\"inherits\":\"Generic ABS @System\",\"filament_type\":[\"PLA\"],\"nozzle_temperature\":[\"215\"],\"compatible_printers\":[\"My AD5X\"],\"setting_id\":\"cloud_id\"}");
 Put(src,"user/default/process/Fine.json","{\"type\":\"process\",\"name\":\"Fine\",\"layer_height\":\"0.12\",\"compatible_printers\":[\"My AD5X\"]}");
 Put(src,"user/default/filament/Broken.json","{\"type\":\"filament\",\"name\":\"Broken\",\"inherits\":\"Missing ABS\"}");
 Put(src,"user/default/filament/Cycle A.json","{\"type\":\"filament\",\"name\":\"Cycle A\",\"inherits\":\"Cycle B\"}");
 Put(src,"user/default/filament/Cycle B.json","{\"type\":\"filament\",\"name\":\"Cycle B\",\"inherits\":\"Cycle A\"}");
 Put(src,"FlashStudio.conf","{\"presets\":{\"printer\":\"AD5X\",\"filaments\":[\"My PLA\"]},\"models\":[{\"vendor\":\"Flashforge\",\"model\":\"Flashforge AD5X\",\"nozzle_diameter\":\"0.4\"}]}");
 Put(dst,"system/OrcaFilamentLibrary/filament/Generic ABS @System.json","{\"type\":\"filament\",\"name\":\"Generic ABS @System\",\"instantiation\":\"true\",\"filament_type\":[\"ABS\"],\"nozzle_temperature\":[\"250\"],\"filament_id\":\"GFA00\",\"setting_id\":\"BASE00\",\"fan_min_speed\":[\"10\"],\"compatible_printers_condition\":\"printer_model==\\\"AD5M\\\"\"}");
 Put(dst,"user/default/machine/My AD5X.json","{\"type\":\"machine\",\"name\":\"My AD5X\",\"nozzle_diameter\":[\"0.4\"],\"machine_start_gcode\":\"ORIGINAL\"}");
 Put(dst,"user/default/machine/My AD5X.info","setting_id = old_cloud");
 Put(dst,"user/other/filament/Keep.json","{\"type\":\"filament\",\"name\":\"Keep\",\"nozzle_temperature\":[\"200\"]}");
 string sl=Path.Combine(src,"system"),dl=Path.Combine(dst,"system");
 var source=Catalog.Load(src,"default",new[]{sl},new[]{dl});var orca=Catalog.Load(dst,"default",new[]{dl},new string[0]);
 var machine=P(source,"machine","My AD5X");var filament=P(source,"filament","My PLA");var process=P(source,"process","Fine");
 var resolved=source.Resolve(filament);Assert(Json.A(resolved,"fan_min_speed")[0]=="10","shared system dependency flattened");Assert(Json.A(resolved,"nozzle_temperature")[0]=="215","source override preserved");
 var m=source.Resolve(machine);Assert(Json.S(m,"machine_start_gcode")=="G28 X Y","machine override preserved");Assert(Json.A(m,"nozzle_diameter")[0]=="0.4","machine inherited array preserved");
 var relevant=source.RelevantMachines();Assert(relevant.Any(p=>p.Name=="AD5X"),"selected system machine shown");Assert(relevant.Any(p=>p.Name=="My AD5X"),"custom machine shown");Assert(!relevant.Any(p=>p.Name=="Creator 5"),"unused built-in hidden");Assert(!relevant.Any(p=>p.Name=="AD5X 0.6"),"unselected nozzle hidden");
 Assert(source.Related(filament,machine)==true,"filament grouped with its machine");Assert(source.Related(process,machine)==true,"print preset grouped with machine");Assert(source.Related(filament,P(source,"machine","Creator 5"))==false,"unrelated grouping rejected");
 Throws(()=>source.Resolve(P(source,"filament","Broken")),"unresolved parent reported");Throws(()=>source.Resolve(P(source,"filament","Cycle A")),"cycles rejected");
 var selected=new[]{machine,filament,process};var plan=Planner.Prepare(source,orca,selected,new Dictionary<string,string>());Assert(plan.Count==3,"only selected presets prepared");Assert(plan.All(t=>Json.S(t.Data,"version")!=""),"all user files include required Orca version metadata");Assert(!plan.Any(t=>t.Name=="Creator 5"),"no stray built-ins imported");
 var tm=plan.Single(t=>t.Source.Type=="machine");var tf=plan.Single(t=>t.Source.Type=="filament");Assert(tm.Name=="My AD5X [Flash Studio]","name collision safely renamed");Assert(Json.A(tf.Data,"compatible_printers")[0]==tm.Name,"renamed printer mapping preserved");Assert(Path.GetFileNameWithoutExtension(tm.Path)==tm.Name,"filename agrees with Orca preset identity");Assert(!tf.Data.ContainsKey("setting_id"),"cloud identity removed");Assert(!tf.Warnings.Any(),"copied printer fulfills filament dependency");
 Assert(Planner.FileName("normal name @Printer")=="normal name @Printer.json","clean filename no artificial hash");Assert(!Planner.SafeName("a:b/c").Contains(":"),"invalid Windows chars normalized");Assert(Planner.SafeName("CON")=="_CON","reserved filename protected");
 var actions=new Dictionary<string,string>{{machine.Key,"Replace user"},{filament.Key,"Skip"}};var replacement=Planner.Prepare(source,orca,new[]{machine,filament},actions);Assert(replacement.Count==1,"skip respected");Assert(replacement[0].Path==P(orca,"machine","My AD5X").Path,"replace targets original user file");
 var changes=Planner.Changes(plan);var backup=Backup.Apply(dst,"Copy test",changes);Assert(File.Exists(tf.Path),"selected filament written");Assert(!File.Exists(Path.Combine(dst,"user/default/machine/Creator 5.json")),"unused built-in not written");Assert(Json.S(Json.Read(P(orca,"machine","My AD5X").Path),"machine_start_gcode")=="ORIGINAL","keep both leaves original untouched");Assert(File.Exists(Path.Combine(dst,"user/other/filament/Keep.json")),"other account untouched");
 var restore=Backup.RestorePlan(backup,dst);Backup.Apply(dst,"Undo copy",restore);Assert(!File.Exists(tf.Path),"undo removes imported additions");Assert(File.Exists(P(orca,"machine","My AD5X").Path),"undo preserves preexisting presets");
 var replaceChanges=Planner.Changes(replacement);Assert(replaceChanges.Count==2,"stale info sidecar included");var replaceBackup=Backup.Apply(dst,"Replace test",replaceChanges);Assert(!File.Exists(Path.ChangeExtension(replacement[0].Path,".info")),"cloud sidecar removed");Backup.Apply(dst,"Undo replace",Backup.RestorePlan(replaceBackup,dst));Assert(File.Exists(Path.ChangeExtension(replacement[0].Path,".info")),"sidecar restored");Assert(Json.S(Json.Read(replacement[0].Path),"machine_start_gcode")=="ORIGINAL","original contents restored");
 var target=P(orca,"filament","Generic ABS @System");var system=Planner.ReplaceSystem(source,filament,orca,target,true);Assert(system.Path==target.Path,"system replacement exact target");Assert(Json.S(system.Data,"setting_id")=="BASE00","system ID retained");Assert(Json.S(system.Data,"filament_id")=="GFA00","system material ID retained");Assert(Json.S(system.Data,"name")==target.Name,"system name retained");Assert(Json.S(system.Data,"compatible_printers_condition")==Json.S(target.Data,"compatible_printers_condition"),"target compatibility retained");Assert(Json.A(system.Data,"nozzle_temperature")[0]=="215","material settings replaced");
 var sysBackup=Backup.Apply(dst,"System test",Planner.Changes(new[]{system}));Assert(Json.A(Json.Read(target.Path),"nozzle_temperature")[0]=="215","system file updated");Backup.Apply(dst,"Undo system",Backup.RestorePlan(sysBackup,dst));Assert(Json.A(Json.Read(target.Path),"nozzle_temperature")[0]=="250","system definition restored");
 var outside=Path.Combine(home,"outside.json");Throws(()=>Backup.Apply(dst,"Invalid",new List<Change>{new Change{Path=outside,Data=new byte[0]}}),"out-of-root writes blocked");
 string concurrent=Path.Combine(dst,"user/default/filament/concurrent.json");Put(dst,"user/default/filament/concurrent.json","original");string state=Planner.State(concurrent);File.WriteAllText(concurrent,"changed");Throws(()=>Backup.Apply(dst,"Stale",new List<Change>{new Change{Path=concurrent,Expected=state,Data=new byte[0]}}),"stale preview rejected");Assert(File.ReadAllText(concurrent)=="changed","concurrent file not clobbered");
 // Force a write failure after one change; the original file must be restored.
 string rollback=Path.Combine(dst,"user/default/filament/rollback.json");File.WriteAllText(rollback,"before");string blocker=Path.Combine(dst,"blocker");File.WriteAllText(blocker,"not a directory");
 Throws(()=>Backup.Apply(dst,"Rollback",new List<Change>{new Change{Path=rollback,Data=Encoding.UTF8.GetBytes("after")},new Change{Path=Path.Combine(blocker,"fail.json"),Data=new byte[0]}}),"write failure propagated");Assert(File.ReadAllText(rollback)=="before","earlier write rolled back on failure");
 var userFiles=Files.ProfileFiles(dst,false);Assert(userFiles.All(p=>!Files.Inside(p,Path.Combine(dst,"system"))),"delete all user presets excludes system");Assert(userFiles.Any(p=>p.Contains("other")),"all-account user deletion scope includes other account");
 var delete=Files.DeleteChanges(new[]{P(orca,"machine","My AD5X").Path});var deleteBackup=Backup.Apply(dst,"Delete test",delete);Assert(!File.Exists(delete[0].Path),"delete applied");Backup.Apply(dst,"Undo delete",Backup.RestorePlan(deleteBackup,dst));Assert(File.Exists(delete[0].Path),"deleted preset restored");
 string scope=Path.Combine(dst,"user/default/filament");var snapshot=Backup.Apply(dst,"Snapshot",Files.DeleteChanges(Directory.GetFiles(scope)),true,new List<string>{scope});Put(dst,"user/default/filament/new-after-snapshot.json","{}");var restoreSnapshot=Backup.RestorePlan(snapshot,dst);Assert(restoreSnapshot.Any(c=>c.Path.EndsWith("new-after-snapshot.json")&&c.Data==null),"snapshot restore removes later additions");
 Throws(()=>Backup.RestorePlan(snapshot,src),"wrong backup destination rejected");
 // Permanent deletion does not leave a saved backup, and saved backups have independent delete controls.
 int before=Directory.Exists(Backup.Home)?Directory.GetDirectories(Backup.Home).Length:0;
 string permanent=Path.Combine(dst,"user/default/filament/permanent.json");File.WriteAllText(permanent,"{}");
 string retained=Backup.Apply(dst,"Delete without backup",Files.DeleteChanges(new[]{permanent}),false,null,false);
 Assert(retained==null&&!File.Exists(permanent),"permanent deletion removes the live preset without a saved backup");
 Assert(Directory.GetDirectories(Backup.Home).Length==before,"permanent deletion does not add a backup");
 string live=P(orca,"machine","My AD5X").Path;string oldBytes=File.ReadAllText(live);
 Backup.DeleteSaved(new[]{deleteBackup});Assert(!Directory.Exists(deleteBackup),"selected saved backup permanently deleted");
 Assert(File.ReadAllText(live)==oldBytes,"backup deletion does not change live presets");
 Throws(()=>Backup.DeleteSaved(new[]{home}),"backup deletion cannot erase an arbitrary directory");
 var allBackups=Directory.GetDirectories(Backup.Home);Backup.DeleteSaved(allBackups);
 Assert(Directory.GetDirectories(Backup.Home).Length==0,"clear all backups leaves no backup copies");
 // Update manifest and file verification: only this repository's release assets are accepted.
 byte[] binary=new byte[5000];binary[0]=(byte)'M';binary[1]=(byte)'Z';binary[10]=42;
 string staged=Path.Combine(home,"staged.exe");File.WriteAllBytes(staged,binary);
 var meta=new Dictionary<string,object>{{"version","3.1.1.1"},{"size",binary.Length},{"sha256",Planner.Hash(binary)},{"url","https://github.com/SamMarg/slicer-profile-manager/releases/download/v3.1.1.1/SlicerProfileManager.exe"}};
 var release=UpdateProtocol.Parse(Json.Write(meta));UpdateProtocol.Verify(staged,release);Assert(release.Version==new Version(3,1,1,1),"release version parsed");
 meta["url"]="https://example.com/SlicerProfileManager.exe";Throws(()=>UpdateProtocol.Parse(Json.Write(meta)),"updates from another host rejected");
 meta["url"]="https://github.com/Other/Project/releases/download/v1/SlicerProfileManager.exe";Throws(()=>UpdateProtocol.Parse(Json.Write(meta)),"updates from another repository rejected");
 meta["url"]="https://github.com/SamMarg/slicer-profile-manager/releases/download/v3.1.1.1/SlicerProfileManager.exe";
 meta["sha256"]="invalid";Throws(()=>UpdateProtocol.Parse(Json.Write(meta)),"invalid update checksum metadata rejected");
 binary[10]=99;File.WriteAllBytes(staged,binary);Throws(()=>UpdateProtocol.Verify(staged,release),"modified update rejected");
 File.WriteAllBytes(staged,new byte[100]);Throws(()=>UpdateProtocol.Verify(staged,release),"partial update rejected");
 binary[10]=42;File.WriteAllBytes(staged,binary);string exeTarget=Path.Combine(home,"Original.exe");File.WriteAllText(exeTarget,"previous version");
 string previous=UpdateProtocol.Swap(staged,exeTarget);Assert(Planner.Hash(File.ReadAllBytes(exeTarget))==release.Hash,"executable replacement uses complete staged bytes");
 Assert(File.ReadAllText(previous)=="previous version","updater retains old executable until restart");
 UpdateProtocol.Rollback(previous,exeTarget);Assert(File.ReadAllText(exeTarget)=="previous version","failed restart can restore old executable");

 }
}
#endif
