using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using SlicerProfiles;
public class GuiSmokeTests {
 static MainForm form;static int phase,ticks;static Exception failure;static string fixture;
 static object Field(string name){return typeof(MainForm).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);}
 static void Call(string name,params object[]args){typeof(MainForm).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(form,args);}
 static void Assert(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS: "+label);}
 static void Put(string relative,string json){string p=Path.Combine(fixture,relative);Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,json);}
 [STAThread]public static int Main(){
 fixture=Path.Combine(Path.GetTempPath(),"spm-gui-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(fixture);
 try{
 Put("Orca/user/default/filament/Existing.json","{\"name\":\"Existing\",\"type\":\"filament\",\"version\":\"2.0.0.0\"}");
 Put("Orca/system/OrcaFilamentLibrary/filament/Generic PLA @System.json","{\"name\":\"Generic PLA @System\",\"type\":\"filament\",\"instantiation\":\"true\",\"version\":\"2.0.0.0\",\"nozzle_temperature\":[\"210\"],\"setting_id\":\"G001\",\"filament_id\":\"F001\"}");
 Put("Flash/user/default/machine/My AD5X.json","{\"name\":\"My AD5X\",\"type\":\"machine\",\"nozzle_diameter\":[\"0.4\"],\"printer_model\":\"AD5X\",\"version\":\"2.0.0.0\"}");
 Put("Flash/user/default/filament/My PLA.json","{\"name\":\"My PLA\",\"type\":\"filament\",\"compatible_printers\":[\"My AD5X\"],\"nozzle_temperature\":[\"215\"],\"version\":\"2.0.0.0\"}");
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.ThreadException+=(s,e)=>{failure=e.Exception;Application.Exit();};
 form=new MainForm();var timer=new Timer{Interval=300};timer.Tick+=(s,e)=>{try{
 if(++ticks>150)throw new Exception("GUI smoke test timed out");if((bool)Field("busy")||phase>=3)return;
 if(phase==0){((ComboBox)Field("sourcePath")).Text="";((ComboBox)Field("destPath")).Text=Path.Combine(fixture,"Orca");Call("FillAccounts",Field("destPath"),Field("destAccount"));Call("Reload");phase=1;return;}
 if(phase==1){Assert(Field("orca")!=null&&Field("source")==null,"Orca management works without a Flash Studio folder");Call("RequireOrca");((ComboBox)Field("sourcePath")).Text=Path.Combine(fixture,"Flash");Call("FillAccounts",Field("sourcePath"),Field("sourceAccount"));Call("Reload");phase=2;return;}
 phase=3;var source=(Catalog)Field("source");var orca=(Catalog)Field("orca");Assert(source!=null&&orca!=null,"Both catalogs load");var tree=(TreeView)Field("sourceTree");Assert(tree.Nodes.Count>0,"Printer grouping loads");tree.Nodes[0].Checked=true;Assert(((HashSet<string>)Field("picked")).Count==2,"Group selection includes printer and its filament");
 using(var review=new ReviewDialog("Delete",Files.DeleteChanges(new[]{orca.Primary["filament|Existing"].Path}),false))Assert(!review.KeepBackup,"Deletion does not require or default to a saved backup");
 using(var transfer=new TransferDialog(source,orca,source.Primary.Values.Where(p=>p.User).ToArray())){transfer.Show(form);Application.DoEvents();Assert(transfer.Plan!=null&&transfer.Plan.Count==2,"Copy preview prepares exactly the selected presets");transfer.Close();}
 using(var replace=new SystemDialog(source,source.Primary["filament|My PLA"],orca)){replace.Show(form);Application.DoEvents();var targets=(ListBox)typeof(SystemDialog).GetField("targets",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(replace);targets.SelectedIndex=0;Application.DoEvents();Assert(replace.Transfer!=null,"System filament replacement preview works");replace.Close();}
 timer.Stop();form.Close();
 }catch(Exception ex){failure=ex;timer.Stop();form.Close();}};form.Shown+=(s,e)=>timer.Start();Application.Run(form);if(failure!=null)throw failure;
 TestUpdater();Console.WriteLine("PASS: Windows GUI and executable replacement");return 0;
 }catch(Exception e){Console.Error.WriteLine(e);return 1;}finally{try{Directory.Delete(fixture,true);}catch{}}
 }
 static void TestUpdater(){string production=Environment.GetEnvironmentVariable("SPM_TEST_EXE");if(string.IsNullOrEmpty(production))throw new Exception("SPM_TEST_EXE is required");
 string stage=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SlicerProfileManager","Updates",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);string helper=Path.Combine(stage,"SlicerProfileManager.exe"),target=Path.Combine(fixture,"SlicerProfileManager.exe");File.Copy(production,helper);File.Copy(production,target);using(var stream=new FileStream(target,FileMode.Append))stream.WriteByte(123);
 string version=FileVersionInfo.GetVersionInfo(helper).FileVersion;string hash=Planner.Hash(File.ReadAllBytes(helper));var config=new Dictionary<string,object>{{"target",target},{"parentPid",int.MaxValue},{"parentStarted","0"},{"size",new FileInfo(helper).Length},{"sha256",hash},{"version",version},{"url","https://github.com/SamMarg/slicer-profile-manager/releases/download/vtest/SlicerProfileManager.exe"}};string pending=Path.Combine(stage,"pending.json");File.WriteAllText(pending,Json.Write(config));
 using(var p=Process.Start(new ProcessStartInfo(helper,"--apply-update \""+pending+"\""){UseShellExecute=false})){if(!p.WaitForExit(20000)){p.Kill();throw new Exception("Updater helper timed out");}}
 Assert(Planner.Hash(File.ReadAllBytes(target))==hash,"Updater replaces the original executable with verified release bytes");
 Process restarted=null;for(int tries=0;tries<30&&restarted==null;tries++){foreach(var p in Process.GetProcessesByName("SlicerProfileManager"))try{if(string.Equals(p.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase)){restarted=p;break;}p.Dispose();}catch{p.Dispose();}if(restarted==null)System.Threading.Thread.Sleep(100);}
 Assert(restarted!=null,"Updater restarts the replaced application");try{restarted.CloseMainWindow();if(!restarted.WaitForExit(5000)){restarted.Kill();restarted.WaitForExit(5000);}}finally{restarted.Dispose();}
 Assert(!Directory.GetFiles(fixture,"*.incoming-*").Any(),"Updater leaves no pending replacement file");Directory.Delete(stage,true);
 }
}
