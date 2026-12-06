using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading;
namespace SlicerProfiles {
public static class Updater {
 static string Home {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SlicerProfileManager","Updates");}}
 public static string Stage(UpdateRelease release){
 string target=Path.GetFullPath(Application.ExecutablePath);string stage=Path.Combine(Home,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(stage);
 try{
 // A writable sibling is needed for an atomic replacement, even if the app is on another drive.
 string probe=target+".write-test-"+Guid.NewGuid().ToString("N");try{File.WriteAllText(probe,"");}finally{if(File.Exists(probe))File.Delete(probe);}
 string binary=Path.Combine(stage,"SlicerProfileManager.exe");UpdateProtocol.Download(release,binary);
 Version downloaded;if(!Version.TryParse(FileVersionInfo.GetVersionInfo(binary).FileVersion,out downloaded)||downloaded!=release.Version)throw new InvalidDataException("Downloaded executable version does not match the release manifest.");
 var config=new System.Collections.Generic.Dictionary<string,object>{{"target",target},{"parentPid",Process.GetCurrentProcess().Id},{"parentStarted",Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks.ToString()},{"size",release.Size},{"sha256",release.Hash},{"version",release.Version.ToString()},{"url",release.Url}};
 string file=Path.Combine(stage,"pending.json");File.WriteAllText(file,Json.Write(config),new UTF8Encoding(false));return file;
 }catch{try{Directory.Delete(stage,true);}catch{}throw;}
 }
 public static void LaunchHelper(string config){string helper=Path.Combine(Path.GetDirectoryName(config),"SlicerProfileManager.exe");var process=Process.Start(new ProcessStartInfo(helper,"--apply-update "+Quote(config)){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(helper)});if(process==null)throw new IOException("Could not start the update helper. The current app is unchanged.");}
 public static string Quote(string value){return "\""+value.Replace("\"","")+"\"";}
 public static void ApplyPending(string config){string rollback=null,target=null;try{
 if(!Files.Inside(config,Home))throw new InvalidDataException("Unexpected update configuration location.");
 var data=Json.Read(config);var release=UpdateProtocol.Parse(Json.Write(data));string self=Path.GetFullPath(Application.ExecutablePath);target=Path.GetFullPath(Json.S(data,"target"));
 if(!string.Equals(Path.GetDirectoryName(config),Path.GetDirectoryName(self),StringComparison.OrdinalIgnoreCase)||string.Equals(self,target,StringComparison.OrdinalIgnoreCase)||!target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Invalid update replacement paths.");
 UpdateProtocol.Verify(self,release);int pid;if(!int.TryParse(Json.S(data,"parentPid"),out pid))throw new InvalidDataException("Invalid update parent process.");
 try{using(var parent=Process.GetProcessById(pid)){
 long started;if(!long.TryParse(Json.S(data,"parentStarted"),out started)||parent.StartTime.ToUniversalTime().Ticks!=started||!string.Equals(parent.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("The running app does not match the update request.");
 if(!parent.WaitForExit(30000))throw new IOException("The app is still running. Close it and retry the update.");
 }}catch(ArgumentException){}
 // Other copies can keep the image locked; bounded retry gives them time to close.
 Exception last=null;for(int n=0;n<40;n++){try{rollback=UpdateProtocol.Swap(self,target);last=null;break;}catch(IOException e){last=e;Thread.Sleep(250);}}
 if(last!=null)throw last;
 Process.Start(new ProcessStartInfo(target){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)});
 try{if(rollback!=null)File.Delete(rollback);}catch{}
 }catch(Exception e){if(rollback!=null&&target!=null)try{UpdateProtocol.Rollback(rollback,target);Process.Start(target);}catch(Exception restore){MessageBox.Show("Update failed and could not restore the executable: "+restore.Message+"\r\nPrevious executable: "+rollback,"Update recovery",MessageBoxButtons.OK,MessageBoxIcon.Error);}
 MessageBox.Show("Update could not be completed.\r\n"+e.Message+"\r\nYour slicer profiles were not changed.","Update failed",MessageBoxButtons.OK,MessageBoxIcon.Error);}
 }
 public static void CleanOldStaging(){try{if(!Directory.Exists(Home))return;foreach(var dir in Directory.GetDirectories(Home))if(Directory.GetLastWriteTimeUtc(dir)<DateTime.UtcNow.AddDays(-1))try{Directory.Delete(dir,true);}catch{}}catch{}}
}
}
