using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Reflection;
namespace SlicerProfiles {
public class UpdateRelease {
 public Version Version;
 public string Url,Hash,Commit;
 public long Size;
}
public static class UpdateProtocol {
 public const string Repository="SamMarg/slicer-profile-manager";
 public const string ManifestUrl="https://github.com/"+Repository+"/releases/latest/download/update.json";
 public static Version CurrentVersion {get{Version result;return Version.TryParse(FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).FileVersion,out result)?result:new Version(3,1,0,0);}}
 public static UpdateRelease Parse(string json){
 var d=Json.Parse(json);Version version;long size;Uri url;
 if(!Version.TryParse(Json.S(d,"version"),out version)||version.Build<0)throw new InvalidDataException("The release has an invalid version.");
 string hash=Json.S(d,"sha256").ToLowerInvariant();if(!Regex.IsMatch(hash,"^[0-9a-f]{64}$"))throw new InvalidDataException("The release checksum is missing or invalid.");
 if(!long.TryParse(Json.S(d,"size"),out size)||size<4096||size>50*1024*1024)throw new InvalidDataException("The release has an unexpected file size.");
 if(!Uri.TryCreate(Json.S(d,"url"),UriKind.Absolute,out url)||url.Scheme!="https"||!url.Host.Equals("github.com",StringComparison.OrdinalIgnoreCase)||!url.AbsolutePath.StartsWith("/"+Repository+"/releases/download/",StringComparison.Ordinal)||!url.AbsolutePath.EndsWith("/SlicerProfileManager.exe",StringComparison.Ordinal)||!string.IsNullOrEmpty(url.Query)||!string.IsNullOrEmpty(url.Fragment)||!string.IsNullOrEmpty(url.UserInfo))throw new InvalidDataException("The download is not a release from "+Repository+".");
 return new UpdateRelease{Version=version,Url=url.AbsoluteUri,Hash=hash,Size=size,Commit=Json.S(d,"commit")};
 }
 public static UpdateRelease CheckLatest(){try{using(var web=new ReleaseClient())return Parse(web.DownloadString(ManifestUrl+"?check="+DateTime.UtcNow.Ticks));}catch(WebException e){throw new IOException("Could not check GitHub releases. Check the connection or try again later. "+e.Message,e);}}
 public static void Download(UpdateRelease release,string path){using(var web=new ReleaseClient())web.DownloadFile(release.Url,path);Verify(path,release);}
 public static void Verify(string path,UpdateRelease release){var f=new FileInfo(path);if(!f.Exists||f.Length!=release.Size)throw new InvalidDataException("Update download was incomplete. The current executable was not changed.");var bytes=File.ReadAllBytes(path);if(bytes.Length<2||bytes[0]!='M'||bytes[1]!='Z')throw new InvalidDataException("The update is not a Windows executable.");if(!string.Equals(Planner.Hash(bytes),release.Hash,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Update checksum mismatch. The current executable was not changed.");}
 public static string Swap(string staged,string target){
 string incoming=target+".incoming-"+Guid.NewGuid().ToString("N");string rollback=target+".rollback-"+Guid.NewGuid().ToString("N");
 if(!File.Exists(target))throw new FileNotFoundException("The original executable no longer exists.",target);
 try{File.Copy(staged,incoming);File.Replace(incoming,target,rollback);return rollback;}finally{if(File.Exists(incoming))File.Delete(incoming);}
 }
 public static void Rollback(string previous,string target){if(File.Exists(previous))File.Replace(previous,target,null);}
}
public class ReleaseClient:WebClient {
 public ReleaseClient(){Headers[HttpRequestHeader.UserAgent]="SlicerProfileManager/"+UpdateProtocol.CurrentVersion;Headers[HttpRequestHeader.Accept]="application/octet-stream";ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;}
 protected override WebRequest GetWebRequest(Uri address){var request=base.GetWebRequest(address);request.Timeout=30000;var http=request as HttpWebRequest;if(http!=null){http.ReadWriteTimeout=30000;http.AllowAutoRedirect=true;}return request;}
}
}
