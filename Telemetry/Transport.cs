using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Telemetry
{
    sealed class PortChoice
    {
        public string Name, Identity, Label;
        public override string ToString() { return Label; }

        public static List<PortChoice> ListPorts()
        {
            var ports = SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => {int n; return int.TryParse(name.Substring(Math.Min(3,name.Length)),out n)?n:int.MaxValue;})
                .ToDictionary(name=>name,name=>new PortChoice {Name=name,Identity="",Label=name},StringComparer.OrdinalIgnoreCase);
            var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach(string identity in UsbPorts.Present())
                using(var device=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\"+identity))
                using(var parameters=device==null ? null : device.OpenSubKey("Device Parameters"))
                {
                    string key=parameters==null ? "" : parameters.GetValue("PortName","") as string;
                    PortChoice port;
                    if(string.IsNullOrEmpty(key)||!ports.TryGetValue(key,out port)||ambiguous.Contains(key)) continue;
                    if(port.Identity!="") { port.Identity=""; port.Label=port.Name; ambiguous.Add(key); continue; }
                    port.Identity=identity;
                    string service=device.GetValue("Service","") as string;
                    port.Label=port.Name+(service!=null && service.StartsWith("silabser",StringComparison.OrdinalIgnoreCase) ? " · CP210x" : " · USB");
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return ports.Values.OrderBy(p => {int n; return int.TryParse(p.Name.Substring(3),out n)?n:int.MaxValue;}).ToList();
        }
    }

    sealed class PortConfig
    {
        public string Name="", Identity="";
        public int Baud=57600;
        public PortConfig Clone() { return new PortConfig { Name=Name, Identity=Identity, Baud=Baud }; }
    }

    sealed class Preferences
    {
        public readonly PortConfig[] Ports={new PortConfig(),new PortConfig()};
        public int Relay;
        public int RelayPort=14550;
        public bool FollowSystemAnimations;

        public static Preferences Load(string path)
        {
            var config=new Preferences();
            try
            {
                var lines=File.ReadAllLines(path);
                for(int i=0;i<2 && i<lines.Length;i++)
                {
                    var values=lines[i].Split('\t'); int baud;
                    if(values.Length!=3 || !int.TryParse(values[2],out baud) || baud<1200 || baud>2000000) continue;
                    config.Ports[i].Name=values[0];config.Ports[i].Identity=values[1];config.Ports[i].Baud=baud;
                }
                int relay,port;
                if(lines.Length>=4 && int.TryParse(lines[2],out relay) && relay>=0 && relay<=2 &&
                   int.TryParse(lines[3],out port) && port>0 && port<=65535)
                { config.Relay=relay;config.RelayPort=port; }
                if (lines.Length >= 5) bool.TryParse(lines[4], out config.FollowSystemAnimations);
            }
            catch(IOException) {}
            catch(UnauthorizedAccessException) {}
            return config;
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllLines(temp,Ports.Select(port=>port.Name+"\t"+port.Identity+"\t"+port.Baud)
                    .Concat(new[]{Relay.ToString(),RelayPort.ToString(),FollowSystemAnimations.ToString()}));
                if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }

    sealed class SerialInput
    {
        public const string AccessDenied = "串口被占用或访问被拒绝";
        public const string PeerPortInUse = "串口已被另一路使用";
        readonly Engine engine;
        readonly int link;
        CancellationTokenSource cancel;
        Task loop;
        public SerialInput(Engine engine,int link) {this.engine=engine;this.link=link;}
        public bool Active {get {return loop!=null&&!loop.IsCompleted;}}
        public void Start(PortConfig binding)
        {
            if(Active) return;
            if(cancel!=null) cancel.Dispose();
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            engine.Live[link].Transition(binding.Name,false,"连接中",true);
            loop=Task.Factory.StartNew(()=>ReadLoop(binding,token),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        }

        void ReadLoop(PortConfig binding,CancellationToken token)
        {
            var buffer=new byte[4096];
            string name=binding.Name;
            try
            {
                while(!token.IsCancellationRequested)
                {
                    bool reserved = false, opened = false;
                    string state = "串口断开";
                    try
                    {
                        var ports=PortChoice.ListPorts();
                        var source=binding.Identity.Length==0
                            ? ports.FirstOrDefault(p=>string.Equals(p.Name,binding.Name,StringComparison.OrdinalIgnoreCase))
                            : ports.FirstOrDefault(p=>string.Equals(p.Identity,binding.Identity,StringComparison.OrdinalIgnoreCase));
                        if(source==null)
                        {
                            state = "等待串口";
                        }
                        else
                        {
                            if (token.IsCancellationRequested) break;
                            name = source.Name;
                            reserved = engine.TryReservePort(name);
                            if (!reserved) state = PeerPortInUse;
                            else using(var port = new SerialPort(name,binding.Baud,Parity.None,8,StopBits.One)
                            {
                                Handshake=Handshake.None,DtrEnable=false,RtsEnable=false,ReadTimeout=200,ReadBufferSize=16384
                            })
                            {
                                port.Open(); opened=true;
                                engine.Transition(link,name,true,"等待数据",true);
                                while(!token.IsCancellationRequested)
                                {
                                    try
                                    {
                                        int read=port.Read(buffer,0,buffer.Length);
                                        if(read>0) engine.Receive(link,buffer,read,Clock.Now);
                                    }
                                    catch(TimeoutException) {}
                                }
                            }
                        }
                    }
                    catch(UnauthorizedAccessException) { state = AccessDenied; }
                    catch(System.Security.SecurityException) { state = AccessDenied; }
                    catch(IOException error)
                    {
                        const int sharingViolation = unchecked((int)0x80070020);
                        const int accessDenied = unchecked((int)0x80070005);
                        if (error.HResult == sharingViolation || error.HResult == accessDenied) state = AccessDenied;
                        else if (!opened) state = "无法打开串口";
                    }
                    catch(InvalidOperationException) { if (!opened) state = "无法打开串口"; }
                    catch(ArgumentException) { state = "串口配置错误"; }
                    finally { if (reserved) engine.ReleasePort(name); }
                    if (token.IsCancellationRequested) state = "未连接";
                    if (opened) engine.Transition(link,name,false,state,false);
                    else engine.Live[link].Transition(name,false,state,false);
                    token.WaitHandle.WaitOne(900);
                }
            }
            finally { engine.Live[link].Transition(name,false,"未连接",false); }
        }

        public Task Stop()
        {
            if(cancel!=null) cancel.Cancel();
            return loop ?? Task.FromResult(0);
        }
    }

    sealed class RecordBlock
    {
        public byte Link, Kind;
        public long At;
        public byte[] Bytes;
    }

    sealed class FlightRecorder
    {
        internal const int Magic=0x314C5444;
        readonly BlockingCollection<RecordBlock> queue=new BlockingCollection<RecordBlock>(4096);
        readonly Task writer;
        readonly string path;
        readonly Action<string> failure;
        readonly object gate=new object();
        readonly long started;
        volatile bool accepting=true;
        string fault;
        public string PathName { get { return path; } }
        public bool Active { get { return accepting; } }
        public long Started { get { return started; } }

        public FlightRecorder(string directory,bool demo,Action<string> failure)
        {
            this.failure=failure;
            started=Clock.Now;
            var utc=DateTime.UtcNow;
            Directory.CreateDirectory(directory);
            path=Path.Combine(directory,utc.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss-fff",CultureInfo.InvariantCulture)+
                (demo?"_模拟":"")+".dlt");
            var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read,65536);
            writer=Task.Factory.StartNew(()=>Save(stream,utc,demo),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
        }

        public void Write(int link,int kind,byte[] data,int length,long at)
        {
            if(!accepting||at<started) return;
            lock(gate)
            {
                if(!accepting) return;
                var copy=new byte[length];
                if(length>0) Buffer.BlockCopy(data,0,copy,0,length);
                if(queue.TryAdd(new RecordBlock {Link=(byte)link, Kind=(byte)kind, At=at-started,Bytes=copy})) return;
                fault="录制写入积压，已停止";
                accepting=false;
                queue.CompleteAdding();
            }
        }

        IEnumerable<RecordBlock> OrderedBlocks()
        {
            var pending=new SortedDictionary<long,List<RecordBlock>>();
            long latest=0;
            int count=0;
            foreach(var block in queue.GetConsumingEnumerable())
            {
                latest=Math.Max(latest,block.At);
                List<RecordBlock> bucket;
                if(!pending.TryGetValue(block.At,out bucket))
                {bucket=new List<RecordBlock>();pending.Add(block.At,bucket);}
                bucket.Add(block);count++;
                while(pending.Count>0)
                {
                    var first=pending.First();
                    if(latest-first.Key<250&&count<1024)break;
                    pending.Remove(first.Key);count-=first.Value.Count;
                    foreach(var item in first.Value)yield return item;
                }
            }
            foreach(var group in pending.Values)foreach(var item in group)yield return item;
        }

        void Save(FileStream stream,DateTime utc,bool demo)
        {
            try
            {
                using(stream)
                using(var outFile=new BinaryWriter(stream))
                {
                    outFile.Write(Magic); outFile.Write(utc.Ticks); outFile.Write(demo);
                    long lastSync=Clock.Now;
                    foreach(var block in OrderedBlocks())
                    {
                        outFile.Write(block.Link);outFile.Write(block.Kind);outFile.Write(block.At);
                        outFile.Write((ushort)block.Bytes.Length);outFile.Write(block.Bytes);
                        if(Clock.Now-lastSync>2000) {outFile.Flush();lastSync=Clock.Now;}
                    }
                    outFile.Flush();stream.Flush(true);
                }
            }
            catch(IOException) { fault="录制写入失败"; }
            catch(UnauthorizedAccessException) { fault="录制目录不可写"; }
            finally
            {
                lock(gate) { accepting=false; if(!queue.IsAddingCompleted) queue.CompleteAdding(); }
                if(fault!=null) failure(fault);
            }
        }

        public Task Stop()
        {
            lock(gate) { accepting=false; if(!queue.IsAddingCompleted) queue.CompleteAdding(); }
            return writer;
        }
    }

    sealed class FlightFile
    {
        public string PathName;
        public DateTime Started;
        public bool Demo;
        public long Duration;
        public bool Partial;
        public long Bytes;
        public bool IsCsv { get { return HasExtension(PathName,".csv"); } }
        public bool CsvRequiresSort;
        public string Label { get { return IsCsv ? Path.GetFileNameWithoutExtension(PathName) :
            Started.ToLocalTime().ToString("yyyy-MM-dd  HH:mm:ss",CultureInfo.InvariantCulture); } }
        public string Kind { get { return IsCsv ? "CSV" : Demo ? "模拟" : "飞行"; } }
        public string Size { get { return (Bytes/1024.0).ToString("F0",CultureInfo.InvariantCulture)+" KB"; } }

        static bool HasExtension(string path,string extension)
        {return string.Equals(Path.GetExtension(path),extension,StringComparison.OrdinalIgnoreCase);}

        public static bool IsRecording(string path) {return HasExtension(path,".dlt")||HasExtension(path,".csv");}

        public static FlightFile Inspect(string path)
        {
            var result=new FlightFile {PathName=path,Bytes=new FileInfo(path).Length};
            if(result.IsCsv) {CsvFlight.Inspect(result);return result;}
            using(var input=Open(path))
            {
                if(input.ReadInt32()!=FlightRecorder.Magic) throw new InvalidDataException("无法识别该记录");
                result.Started=new DateTime(input.ReadInt64(),DateTimeKind.Utc);
                result.Demo=input.ReadBoolean();
                while(input.BaseStream.Position<input.BaseStream.Length)
                {
                    if(input.BaseStream.Length-input.BaseStream.Position<12) {result.Partial=true;break;}
                    var link=input.ReadByte(); var kind=input.ReadByte(); var at=input.ReadInt64();var length=input.ReadUInt16();
                    if(link>1||kind>3||at<0||length>4096||length>input.BaseStream.Length-input.BaseStream.Position)
                    {result.Partial=true;break;}
                    result.Duration=Math.Max(result.Duration,at);
                    input.BaseStream.Seek(length,SeekOrigin.Current);
                }
            }
            return result;
        }

        static BinaryReader Open(string path)
        { return new BinaryReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite,65536)); }

        public IEnumerable<RecordBlock> Blocks()
        {
            using(var reader=Open(PathName))
            {
                reader.BaseStream.Seek(13,SeekOrigin.Begin);
                while(reader.BaseStream.Length-reader.BaseStream.Position>=12)
                {
                    byte link=reader.ReadByte(),kind=reader.ReadByte();long at=reader.ReadInt64();int size=reader.ReadUInt16();
                    if(link>1||kind>3||at<0||size>4096||size>reader.BaseStream.Length-reader.BaseStream.Position) yield break;
                    yield return new RecordBlock {Link=link,Kind=kind,At=at,Bytes=reader.ReadBytes(size)};
                }
            }
        }

        public static void Apply(RecordBlock block,LinkData[] data)
        {
            var link=data[block.Link];
            if(block.Kind==1 || block.Kind==2) link.Transition("",block.Kind==1,block.Kind==1?"等待数据":"串口断开",block.Kind==1);
            else
            {
                if(block.Kind==3) link.Transition("",true,"等待数据",false);
                link.Read(block.Bytes,block.Bytes.Length,block.At);
            }
        }

        public void Export(string path)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                if(IsCsv) File.Copy(PathName,temp);
                else using(var output=new StreamWriter(temp,false,new UTF8Encoding(true),65536))
                {
                    output.WriteLine(CsvFlight.Header);
                    var data=new[]{new LinkData(),new LinkData()};
                    for(int i=0;i<2;i++)
                    {
                        string name=Engine.Names[i];
                        data[i].Sampled=(metric,sample)=>
                        {
                            var meter=Meter.All[(int)metric];
                            output.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1:O},{2},{3},{4},{5},{6},{7},{8},{9},{10:R},{11},{12}",
                                name,Started.AddMilliseconds(sample.At),sample.At,sample.MessageId,sample.Sys,sample.Comp,
                                sample.SourceTime.HasValue?sample.SourceTime.Value.ToString(CultureInfo.InvariantCulture):"",
                                !sample.SourceTime.HasValue?"":(sample.MessageId==24||sample.MessageId==27||sample.MessageId==105?"us":"ms"),
                                sample.Sensor,metric,sample.Value,meter.Unit,sample.Segment));
                        };
                    }
                    foreach(var block in Blocks()) Apply(block,data);
                }
                if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
            }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }

    sealed class FlightReplay : IDisposable
    {
        readonly FlightFile file;
        IEnumerator<RecordBlock> blocks;
        IEnumerator<CsvPoint> points;
        RecordBlock next;
        bool hasPoint;
        public LinkData[] Links {get;private set;}
        public long Position {get;private set;}

        public FlightReplay(FlightFile file)
        {
            this.file=file;
            try {Reset();}
            catch {Dispose();throw;}
        }
        void Reset()
        {
            Dispose();
            Links=new[]{new LinkData(),new LinkData()};
            if(file.IsCsv)
            {
                var samples=CsvFlight.Read(file.PathName);
                if(file.CsvRequiresSort)samples=samples.OrderBy(point=>point.Sample.At);
                points=samples.GetEnumerator();
                hasPoint=points.MoveNext();
            }
            else
            {
                blocks=file.Blocks().GetEnumerator();
                next=blocks.MoveNext()?blocks.Current:null;
            }
            Position=0;
        }

        public void Seek(long time)
        {
            if(time<Position) Reset();
            if(file.IsCsv)
            {
                while(hasPoint&&points.Current.Sample.At<=time)
                {
                    var point=points.Current;
                    Links[point.Link].ImportSample(point.Metric,point.Sample);
                    hasPoint=points.MoveNext();
                }
            }
            else
                while(next!=null && next.At<=time) {FlightFile.Apply(next,Links);next=blocks.MoveNext()?blocks.Current:null;}
            Position=time;
        }

        public void Dispose()
        {
            if(blocks!=null)blocks.Dispose();
            if(points!=null)points.Dispose();
        }
    }

    sealed class Engine : IDisposable
    {
        public static readonly string[] Names={"X7","LR24-F"};
        public readonly LinkData[] Live={new LinkData(),new LinkData()};
        public readonly SerialInput[] Inputs;
        readonly HashSet<string> reservedPorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly object relayGate=new object();
        readonly byte[][] heartbeat={null,null};
        readonly object[] heartbeatGates={new object(),new object()};
        UdpClient relay;
        int relayLink=-1;
        volatile FlightRecorder recorder;
        public string RelayError {get;private set;}
        public string RecordingError {get;private set;}
        public FlightRecorder Recorder {get {return recorder;}}

        public Engine()
        {
            Inputs=new[]{new SerialInput(this,0),new SerialInput(this,1)};
            for(int i=0;i<2;i++)
            {
                int link=i;
                Live[i].Relaying=bytes =>
                {
                    bool v2=bytes[0]==0xfd;
                    if((v2 && bytes[7]==0 && bytes[8]==0 && bytes[9]==0) || (!v2&&bytes[5]==0))
                    {
                        int offset=v2?10:6;
                        if(bytes[1]>5 && bytes[offset+4]!=6 && bytes[offset+5]!=8)
                            lock(heartbeatGates[link]) heartbeat[link]=bytes;
                    }
                    lock(relayGate)
                    {
                        if(relayLink!=link||relay==null) return;
                        try {relay.Send(bytes,bytes.Length);RelayError=null;}
                        catch(SocketException) {RelayError="本地转发失败";}
                    }
                };
            }
        }

        public bool TryReservePort(string name)
        {
            lock (reservedPorts) return reservedPorts.Add(name);
        }

        public void ReleasePort(string name)
        {
            lock (reservedPorts) reservedPorts.Remove(name);
        }

        public void Transition(int link,string name,bool open,string state,bool reset)
        {
            if(reset) lock(heartbeatGates[link]) heartbeat[link]=null;
            Live[link].Transition(name,open,state,reset);
            var active=recorder;
            if(active!=null) active.Write(link,open?1:2,null,0,Clock.Now);
        }

        public void Receive(int link,byte[] data,int length,long at)
        {
            var active=recorder;
            if(active!=null) active.Write(link,0,data,length,at);
            Live[link].Read(data,length,at);
        }

        public void Relay(int selected,int port)
        {
            lock(relayGate)
            {
                if(relay!=null) {relay.Close();relay=null;}
                relayLink=selected;
                RelayError=null;
                if(selected<0) return;
                relay=new UdpClient(AddressFamily.InterNetwork);
                relay.Connect(IPAddress.Loopback,port);
            }
        }

        public void StartRecording(string dir,bool demo)
        {
            if(recorder!=null) return;
            RecordingError=null;
            var session=new FlightRecorder(dir,demo,error=>RecordingError=error);
            for(int k=0;k<2;k++)
            {
                var info=Live[k].Inspect(Clock.Now);
                if(info.Open) session.Write(k,1,null,0,session.Started);
                lock(heartbeatGates[k])
                {
                    var last=heartbeat[k];
                    if(last!=null&&info.Heartbeat>=0 && Clock.Now-info.Heartbeat<3200)
                        session.Write(k,3,last,last.Length,session.Started);
                }
            }
            recorder=session;
        }

        public async Task StopRecording()
        {
            var current=recorder;
            if(current==null) return;
            await current.Stop().ConfigureAwait(false);
            if(recorder==current) recorder=null;
        }

        public void Dispose()
        {
            try { Task.WaitAll(new[]{Inputs[0].Stop(),Inputs[1].Stop(),StopRecording()},2500); }
            catch(AggregateException) {}
            Relay(-1,14550);
        }
    }
}
