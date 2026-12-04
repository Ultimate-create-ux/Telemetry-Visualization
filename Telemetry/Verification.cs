using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Telemetry
{
    static class Verification
    {
        static void Require(bool ok,string detail)
        { if(!ok)throw new InvalidOperationException(detail); }

        public static string Check(string directory)
        {
            var summary=new StringBuilder();
            byte[] heartbeat={254,9,7,1,1,0,0,0,0,0,2,3,129,4,3,130,85};
            var reader=new MavReader();int accepted=0;
            Action<Message> callback=frame=>{Require(frame.Id==0&&frame.System==1&&frame.Component==1,"Bad decoded identity");accepted++;};
            reader.Push(heartbeat,4,callback);
            Require(accepted==0,"Partial heartbeat was decoded");
            var rest=heartbeat.Skip(4).ToArray();
            reader.Push(rest,rest.Length,callback);
            Require(accepted==1&&reader.Errors==0,"Golden v1 heartbeat was not decoded");
            heartbeat[heartbeat.Length-1]^=1;
            reader.Push(heartbeat,heartbeat.Length,callback);
            Require(accepted==1&&reader.Errors==1,"Corrupt CRC accepted");
            var v2=MavReader.Frame(0,new byte[]{0,0,0,0,2,3,129,4,3},8,false,true);
            reader.Push(v2,v2.Length,callback);
            Require(accepted==2,"Signed v2 transport frame was not decoded");
            summary.AppendLine("PASS MAVLink v1/v2 framing, split reads, signature length and CRC rejection");

            Directory.CreateDirectory(directory);
            using(var engine=new Engine())
            {
                engine.StartRecording(directory,true);
                var demo=new DemoSource(engine);
                demo.Tick(Clock.Now+5500);
                long? delta=LinkData.ArrivalDifference(engine.Live[0],engine.Live[1],Clock.Now+5500);
                Require(delta==DemoSource.LrDelay,"Shared sample arrival difference");
                for(int i=0;i<2;i++)
                {
                    Require(engine.Live[i].Latest(Metric.Roll).HasValue,"Missing attitude");
                    Require(engine.Live[i].Latest(Metric.Az).HasValue,"Missing IMU");
                    Require(engine.Live[i].Latest(Metric.RelativeAltitude).HasValue,"Missing altitude");
                }
                summary.AppendLine("PASS Two independent streams, attitude, IMU, relative altitude and same-sample arrival delta");

                string path=engine.Recorder.PathName;
                engine.StopRecording().GetAwaiter().GetResult();
                var session=FlightFile.Inspect(path);
                Require(session.Demo && session.Duration>4000 && !session.Partial,"Recorded file is incomplete");
                using(var player=new FlightReplay(session))
                {
                    player.Seek(session.Duration);
                    Require(player.Links.ToList().All(x=>x.Latest(Metric.Az).HasValue),"Replayed IMU unavailable");
                    player.Seek(1000);
                    Require(player.Position==1000 && player.Links[0].Latest(Metric.Roll).HasValue,"Backward seek did not rebuild state");
                }
                string csv=Path.Combine(directory,"acceptance.csv");
                session.Export(csv);
                var csvRows=File.ReadAllLines(csv);
                Require(csvRows.Length>100&&csvRows.Any(x=>x.StartsWith("X7,"))&&csvRows.Any(x=>x.StartsWith("LR24-F,")),"Dual-link CSV missing");
                summary.AppendLine("PASS Record, replay, backward seek and CSV export");

                var csvLibrary=Path.Combine(directory,"imported");
                var imported=CsvFlight.Import(csv,csvLibrary);
                Require(FlightFile.IsRecording(imported.PathName)&&imported.IsCsv&&imported.Kind=="CSV"&&
                    imported.Label=="acceptance"&&imported.Started==session.Started,"CSV missing from replay library");
                imported=FlightFile.Inspect(imported.PathName);
                using(var source=new FlightReplay(session))
                using(var player=new FlightReplay(imported))
                {
                    source.Seek(imported.Duration);
                    player.Seek(imported.Duration);
                    for(int link=0;link<2;link++)
                        foreach(var metric in new[]{Metric.Roll,Metric.RelativeAltitude,Metric.Az})
                        {
                            var expected=source.Links[link].Latest(metric);
                            var actual=player.Links[link].Latest(metric);
                            Require(expected.HasValue&&actual.HasValue&&expected.Value.At==actual.Value.At&&
                                Math.Abs(expected.Value.Value-actual.Value.Value)<1e-10,"CSV changed a recorded sample");
                        }
                    player.Seek(1000);
                    Require(player.Position==1000&&player.Links[0].Latest(Metric.Roll).HasValue&&
                        player.Links[1].Latest(Metric.Roll).Value.At<=1000,"CSV backward seek failed");
                }
                string exportedAgain=Path.Combine(directory,"csv-reexport.csv");
                imported.Export(exportedAgain);
                Require(File.ReadAllBytes(csv).SequenceEqual(File.ReadAllBytes(exportedAgain)),"CSV re-export changed the source");
                string invalid=Path.Combine(directory,"invalid.csv");
                File.WriteAllText(invalid,"link,host_elapsed_ms,metric,value\nX7,0,Roll,invalid");
                bool rejected=false;
                try {CsvFlight.Import(invalid,csvLibrary);}
                catch(InvalidDataException) {rejected=true;}
                Require(rejected&&Directory.GetFiles(csvLibrary).Length==1,"Invalid CSV left a library entry");
                summary.AppendLine("PASS CSV import, library entry, original samples, backward seek and invalid input cleanup");

                long now=Clock.Now+5500;
                engine.Transition(0,"",false,"串口断开",false);
                Require(!engine.Live[0].Inspect(now).Open&&engine.Live[1].Inspect(now).Open,"Peer link interrupted on disconnect");
                summary.AppendLine("PASS One link disconnect leaves peer running");
            }
            return summary.ToString();
        }

        public static string Probe(string first,string second)
        {
            using(var engine=new Engine())
            {
                string[] names={first,second};
                var ports=PortChoice.ListPorts();
                for(int i=0;i<2;i++)
                {
                    var port=ports.FirstOrDefault(p=>p.Name==names[i]);
                    if(port!=null)engine.Inputs[i].Start(new PortConfig{Name=port.Name,Identity=port.Identity,Baud=57600});
                }
                Thread.Sleep(7500);
                var report=new StringBuilder();
                for(int i=0;i<2;i++)
                {
                    var port=ports.FirstOrDefault(p=>p.Name==names[i]);
                    var info=engine.Live[i].Inspect(Clock.Now);
                    report.AppendFormat(CultureInfo.InvariantCulture,"{0} | {1} | USB identity: {2} | valid frames: {3} | CRC errors: {4} | heartbeat: {5} | attitude: {6} | IMU: {7}\n",
                        names[i],info.State,port!=null&&port.Identity.Length>0,info.Frames,info.Bad,info.Heartbeat>=0,
                        info.Attitude>=0,engine.Live[i].Latest(Metric.Az).HasValue||engine.Live[i].Latest(Metric.RawAz).HasValue);
                }
                return report.ToString();
            }
        }
    }
}
