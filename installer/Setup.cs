using Microsoft.Win32;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

[assembly: AssemblyTitle("Stadium Duo Setup")]
[assembly: AssemblyProduct("Stadium Duo")]
[assembly: AssemblyVersion("0.2.3.0")]

namespace StadiumDuoSetup
{
    static class Package
    {
        public const string Game="Fire Up the Stadium";
        const string LoaderHash="6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755";
        static bool CanUpgrade(string hash) =>
            hash=="4D4EFD7E3600B829480E8DA27A324859D9F97974BD0582E50F9B6C4A456BBE79" ||
            hash=="94407B756A4B6746CCAC32C05C7D0D404D120F5A81A1955EA87D886D0764ABCF" ||
            hash=="BFAF3CF3CA8EC3E3EDD75821A114757C2DCB019AD3FFB06ABE7C44B62389853E" ||
            hash=="8EFE70B490F47CE204E5577A4670C4C5D19B9B2E17C3297F2B0D4C55FC696A89";
        const string Mod=@"BepInEx\plugins\StadiumDuo.dll";
        const string Receipt=@"BepInEx\StadiumDuo.install";
        public static string T(string ru,string en) => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru"?ru:en;
        static string Hash(byte[] bytes)
        {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        static byte[] Read(Stream source)
        {
            if(source==null) throw new InvalidDataException("Resource missing");
            using(source) using(var dest=new MemoryStream()) { source.CopyTo(dest);return dest.ToArray(); }
        }
        static byte[] Resource(string name) => Read(Assembly.GetExecutingAssembly().GetManifestResourceStream(name));
        static Dictionary<string,byte[]> Loader()
        {
            var bytes=Resource("BepInEx.zip");
            if(Hash(bytes)!=LoaderHash) throw new InvalidDataException("BepInEx checksum");
            var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
            using(var zip=new ZipArchive(new MemoryStream(bytes)))
            foreach(var part in zip.Entries)
            {
                string key=part.FullName.Replace('/','\\');
                if(part.Name.Length==0 || key=="changelog.txt") continue;
                if(key=="winhttp.dll" || key=="doorstop_config.ini" || key==".doorstop_version" || key.StartsWith(@"BepInEx\core\",StringComparison.OrdinalIgnoreCase))
                    files.Add(key,Read(part.Open()));
            }
            return files;
        }
        static Dictionary<string,byte[]> Extras()
        {
            return new Dictionary<string,byte[]>{{Mod, Resource("StadiumDuo.dll")},
                {@"BepInEx\StadiumDuo-notices\LICENSES.txt",Resource("Notices")},
                {@"BepInEx\StadiumDuo-notices\Doorstop-4.6.0-source.zip",Resource("DoorstopSource")}};
        }
        public static string Locate()
        {
            string steam=(string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath",null);
            if(string.IsNullOrEmpty(steam)) return "";
            var paths=new List<string>{steam};
            string config=Path.Combine(steam,@"steamapps\libraryfolders.vdf");
            if(File.Exists(config))
                foreach(Match m in Regex.Matches(File.ReadAllText(config),"\"path\"\\s*\"([^\"]+)\"",RegexOptions.IgnoreCase))
                    paths.Add(m.Groups[1].Value.Replace(@"\\",@"\"));
            foreach(string path in paths)
            {
                string dir=Path.GetFullPath(Path.Combine(path,"steamapps","common",Game));
                if(File.Exists(Path.Combine(dir,Game+".exe"))) return dir;
            }
            return "";
        }
        static string Resolve(string root,string relative)
        {
            if(string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative) || relative.Contains("..") || relative.Contains(":"))
                throw new InvalidDataException("Path");
            string path=Path.GetFullPath(Path.Combine(root,relative));
            if(!path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Path");
            string p=root;
            foreach(string part in relative.Split('\\','/'))
            {
                p=Path.Combine(p,part);
                if((Directory.Exists(p)||File.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException(T("Символическая ссылка в пути установки. Проверьте папку игры.","Link in installation path. Check game folder."));
            }
            return path;
        }
        static void Validate(string root,bool install)
        {
            if(!File.Exists(Path.Combine(root,Game+".exe"))) throw new IOException(T("Укажите папку с файлом игры.","Choose the folder containing the game executable."));
            foreach(var process in Process.GetProcessesByName(Game))
            using(process)
            {
                if(process.HasExited) continue;
                if(string.Equals(process.MainModule.FileName,Path.Combine(root,Game+".exe"),StringComparison.OrdinalIgnoreCase))
                    throw new IOException(T("Закройте игру и повторите.","Close the game and retry."));
            }
            if(!install) return;
            string dll=Path.Combine(root,Game+@"_Data\Managed\FireUpTheStadium.dll");
            // Inspect the assembly manifest without executing code from the selected folder.
            try
            {
                if(File.Exists(dll) && AssemblyName.GetAssemblyName(dll).Name=="FireUpTheStadium") return;
            }
            catch(BadImageFormatException) { }
            throw new IOException(T("Не найдена сборка игры FireUpTheStadium.dll. Проверьте файлы в Steam.",
                "Missing or invalid FireUpTheStadium.dll. Verify the game files in Steam."));
        }
        static string Backup()
        {
            string src=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),@"AppData\LocalLow\DNN Interactive",Game,"Saves");
            if(!Directory.Exists(src)) return "";
            string dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"StadiumDuo","Backups",DateTime.Now.ToString("yyyyMMdd-HHmmssfff"));
            int count=0;
            void Copy(string dir,string target)
            {
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException("Saves path is a link");
                foreach(var f in Directory.GetFiles(dir))
                {
                    if(Path.GetFileName(f).Equals("steam_autocloud.vdf",StringComparison.OrdinalIgnoreCase)) continue;
                    if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0) throw new IOException("Save file is a link");
                    Directory.CreateDirectory(target);
                    var to=Path.Combine(target,Path.GetFileName(f)); File.Copy(f,to);
                    if(Hash(File.ReadAllBytes(f))!=Hash(File.ReadAllBytes(to))) throw new IOException("Backup mismatch");
                    count++;
                }
                foreach(var d in Directory.GetDirectories(dir)) Copy(d,Path.Combine(target,Path.GetFileName(d)));
            }
            Copy(src,dest);
            return count==0 ? "" : dest;
        }
        static bool MatchFile(string path,byte[] bytes) => File.Exists(path) && Hash(File.ReadAllBytes(path))==Hash(bytes);
        static void WriteNew(string path,byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                try { f.Write(data,0,data.Length);f.Flush(true); } catch { f.Dispose();File.Delete(path);throw; }
        }
        // Only a known release is eligible. Keep the old binary until the replacement verifies.
        static void Upgrade(string plugin,byte[] next,string previous)
        {
            string temp=plugin+"."+Guid.NewGuid().ToString("N");
            string backup=temp+".previous";
            WriteNew(temp,next);
            try
            {
                if(!MatchFile(temp,next) || Hash(File.ReadAllBytes(plugin))!=previous)
                    throw new IOException("Plug-in changed during installation");
                File.Replace(temp,plugin,backup);
                try
                {
                    if(!MatchFile(plugin,next) || Hash(File.ReadAllBytes(backup))!=previous)
                        throw new IOException("Upgrade verification failed");
                }
                catch { File.Replace(backup,plugin,null);throw; }
                try { File.Delete(backup); } catch(IOException){} catch(UnauthorizedAccessException){}
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
        public static string Apply(string directory,bool install)
        {
            string root=Path.GetFullPath(directory.Trim().Trim('"')).TrimEnd('\\','/');
            Validate(root,install);
            var core=Loader();var extras=Extras();
            string record=Resolve(root,Receipt);
            string plugin=Resolve(root,Mod);
            bool registered=File.Exists(record);
            string own=registered?File.ReadAllText(record).Trim():"";
            if(registered && own!="StadiumDuo/1 bundled" && own!="StadiumDuo/1 shared")
                throw new IOException("Unexpected installation receipt");
            if(!install)
            {
                if(File.Exists(plugin) && !MatchFile(plugin,extras[Mod])) throw new IOException(T("Другая версия мода. Используйте её установщик.","Different plug-in. Use its matching installer."));
                if(!registered && !File.Exists(plugin)) return T("Мод уже удалён.","Already removed.");
                bool foreign=new[]{@"BepInEx\plugins",@"BepInEx\patchers"}.Any(sub=>{
                    string dir=Resolve(root,sub);
                    return Directory.Exists(dir) && Directory.EnumerateFiles(dir,"*.dll",SearchOption.AllDirectories)
                        .Any(p=>!string.Equals(p,plugin,StringComparison.OrdinalIgnoreCase));
                });
                bool removeLoader=own=="StadiumDuo/1 bundled" && !foreign && core.All(pair=>{
                    string p=Resolve(root,pair.Key);
                    return !File.Exists(p) || MatchFile(p,pair.Value);
                });
                foreach(var pair in extras.Concat(removeLoader?core:new Dictionary<string,byte[]>()))
                {
                    string p=Resolve(root,pair.Key);
                    if(MatchFile(p,pair.Value)) File.Delete(p);
                }
                if(registered) File.Delete(record);
                return T("Мод удалён. Сохранения оставлены.","Mod removed. Saves retained.")+
                    (removeLoader?"":T(" Загрузчик сохранён."," Loader retained."));
            }
            bool shared=registered ? own=="StadiumDuo/1 shared" : core.Any(k=>File.Exists(Resolve(root,k.Key)));
            if(shared && !core.Where(pair=>pair.Key.EndsWith(".dll") || pair.Key=="doorstop_config.ini").All(pair=>MatchFile(Resolve(root,pair.Key),pair.Value)))
                throw new IOException(T("Найден другой загрузчик. Файлы не заменены. Для ручной установки см. README.","Another loader was found. No files replaced. See README for manual installation."));
            var files=extras.ToList();
            if(!shared) files.AddRange(core.OrderBy(x=>x.Key=="winhttp.dll"?1:0));
            files.Add(new KeyValuePair<string,byte[]>(Receipt,Encoding.ASCII.GetBytes("StadiumDuo/1 "+(shared?"shared":"bundled"))));
            string previous=null;
            var missing=new List<KeyValuePair<string,byte[]>>();
            foreach(var pair in files)
            {
                string dest=Resolve(root,pair.Key);
                if(!File.Exists(dest)) { missing.Add(pair);continue; }
                if(pair.Key==Mod)
                {
                    string hash=Hash(File.ReadAllBytes(dest));
                    if(CanUpgrade(hash)) {previous=hash;continue;}
                }
                if(!MatchFile(dest,pair.Value)) throw new IOException(T("Файл уже занят. Изменений нет. ","Existing file. No changes. ")+pair.Key);
            }
            if(previous==null && missing.Count==0) return T("Мод уже установлен. Выберите «Мультиплеер» или нажмите F6.","Already installed. Select Multiplayer or press F6.");
            string backup=Backup();
            var added=new Stack<string>();
            try
            {
                foreach(var pair in missing)
                {
                    string dest=Resolve(root,pair.Key);
                    WriteNew(dest,pair.Value); added.Push(dest);
                    if(!MatchFile(dest,pair.Value)) throw new IOException("Verification failed • "+pair.Key);
                }
                if(previous!=null)Upgrade(plugin,extras[Mod],previous);
            }
            catch { foreach(string p in added) try{File.Delete(p);}catch(IOException){} throw; }
            return T("Готово. Запустите игру через Steam. Выберите «Мультиплеер» или нажмите F6.","Installed. Launch through Steam. Select Multiplayer or press F6.")+
                (backup==""?"":Environment.NewLine+T("Копия сохранений  ","Save backup  ")+backup);
        }
    }

    sealed class SetupWindow : Form
    {
        readonly TextBox path=new TextBox();
        readonly Label status=new Label();
        readonly Color amber=Color.FromArgb(255,140,38), navy=Color.FromArgb(26,32,56);
        Label TextBlock(string caption,int x,int y,int width,int height,float size,Color color,bool bold=false)
        {
            var l=new Label{Text=caption,Bounds=new Rectangle(x,y,width,height),Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
            Controls.Add(l);return l;
        }
        Button AddButton(string label,int x,int y,int w,int h,bool primary,Action action)
        {
            var b=new Button{Text=label,Bounds=new Rectangle(x,y,w,h),ForeColor=primary?navy:Color.White,BackColor=primary?amber:Color.FromArgb(76,87,128),
                Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,Font=new Font("Segoe UI",10,FontStyle.Bold)};
            b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>action();Controls.Add(b);return b;
        }
        string T(string ru,string en)=>Package.T(ru,en);
        public SetupWindow()
        {
            AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
            StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;
            BackColor=navy;Text="Stadium Duo   •   0.2.3";ClientSize=new Size(604,380);
            Font=new Font("Segoe UI",10);
            TextBlock("STADIUM DUO",26,17,300,51,20,Color.White,true);
            TextBlock("STEAM    /    WINDOWS x64",390,23,195,40,10,amber,true);
            TextBlock(T("Кооператив до 4 игроков  •  Стадион сохраняется у хоста","Co-op for up to 4 players  •  The host keeps the stadium"),26,72,555,32,11,Color.Gainsboro);
            TextBlock(T("ПАПКА ИГРЫ","GAME FOLDER"),26,124,500,24,9,Color.LightSteelBlue,true);
            path.SetBounds(29,154,482,31);path.Font=new Font("Segoe UI",11);path.BorderStyle=BorderStyle.FixedSingle;
            path.Text=Package.Locate();Controls.Add(path);
            AddButton("...",521,151,55,33,false,()=>{
                using(var dialog=new FolderBrowserDialog{SelectedPath=path.Text,ShowNewFolderButton=false})
                    if(dialog.ShowDialog(this)==DialogResult.OK) path.Text=dialog.SelectedPath;
            });
            AddButton(T("Установить или обновить","Install or update"),28,205,345,46,true,()=>Run(true));
            AddButton(T("Удалить мод","Uninstall mod"),385,205,191,46,false,()=>Run(false));
            status=TextBlock(T("Закройте игру перед установкой. BepInEx 5.4.23.6 уже внутри. Установщик сделает копию имеющихся сохранений.","Close the game first. Includes BepInEx 5.4.23.6. Setup backs up any existing saves."),26,264,552,94,10,Color.LightSteelBlue);
        }
        void Run(bool install)
        {
            try{status.Text=Package.Apply(path.Text,install);status.ForeColor=Color.LightGreen;}
            catch(Exception e){status.ForeColor=Color.LightSalmon;status.Text=e.Message;}
        }
        [STAThread]
        static int Main(string[] args)
        {
            if(args.Length>0)
            {
                if(args.Length!=2 || (args[0]!="--install" && args[0]!="--remove")) return 2;
                try { Package.Apply(args[1],args[0]=="--install");return 0; }
                catch(Exception e) { Console.Error.WriteLine(e.Message);return 1; }
            }
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWindow());return 0;
        }
    }
}
