using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace Telemetry
{
    struct CsvPoint
    {
        public int Link;
        public Metric Metric;
        public Sample Sample;
        public DateTime? Started;
    }

    static class CsvFlight
    {
        public const string Header="link,host_utc,host_elapsed_ms,mavlink_message_id,system_id,component_id,source_time,source_time_unit,sensor,metric,value,unit,segment";
        static readonly CultureInfo Culture=CultureInfo.InvariantCulture;
        static readonly long MaximumElapsed=(long)TimeSpan.MaxValue.TotalMilliseconds-1;

        public static FlightFile Import(string source,string directory)
        {
            Directory.CreateDirectory(directory);
            source=Path.GetFullPath(source);
            directory=Path.GetFullPath(directory);
            if(string.Equals(Path.GetDirectoryName(source),directory,StringComparison.OrdinalIgnoreCase))
                return FlightFile.Inspect(source);

            string name=Path.GetFileNameWithoutExtension(source);
            string temporary=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            try
            {
                using(var input=File.OpenRead(source))
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write))
                    input.CopyTo(output);

                var flight=new FlightFile {PathName=temporary,Bytes=new FileInfo(temporary).Length};
                Inspect(flight);
                for(int index=1;;index++)
                {
                    string suffix=index==1?"":" ("+index.ToString(Culture)+")";
                    string destination=Path.Combine(directory,name+suffix+".csv");
                    try {File.Move(temporary,destination);}
                    catch(IOException) {if(File.Exists(destination))continue;throw;}
                    flight.PathName=destination;
                    return flight;
                }
            }
            finally {if(File.Exists(temporary))File.Delete(temporary);}
        }

        public static void Inspect(FlightFile file)
        {
            DateTime? started=null;
            long previous=-1;
            foreach(var point in Read(file.PathName))
            {
                long elapsed=point.Sample.At;
                if(elapsed<previous)file.CsvRequiresSort=true;
                previous=elapsed;
                file.Duration=Math.Max(file.Duration,elapsed);
                if(!started.HasValue)started=point.Started;
            }
            if(previous<0)throw new InvalidDataException("CSV 里没有可回放的数据");
            file.Started=started??File.GetLastWriteTimeUtc(file.PathName);
        }

        public static IEnumerable<CsvPoint> Read(string path)
        {
            using(var input=new TextFieldParser(path))
            {
                input.SetDelimiters(",");
                string[] columns=ReadFields(input);
                int link=Column(columns,"link"), elapsed=Column(columns,"host_elapsed_ms"),
                    metric=Column(columns,"metric"), value=Column(columns,"value");
                int utc=Column(columns,"host_utc"), segment=Column(columns,"segment");
                if(link<0||elapsed<0||metric<0||value<0)
                    throw new InvalidDataException("CSV 缺少回放列，请选择本程序导出的遥测 CSV");

                while(!input.EndOfData)
                {
                    long line=input.LineNumber;
                    string[] row=ReadFields(input);
                    if(row==null)break;
                    string linkName=Field(row,link);
                    int linkId=Array.FindIndex(Engine.Names,name=>string.Equals(name,linkName,StringComparison.OrdinalIgnoreCase));
                    long at;
                    Metric measure;
                    double reading;
                    int part=0;
                    string segmentText=Field(row,segment);
                    if(linkId<0 || !long.TryParse(Field(row,elapsed),NumberStyles.Integer,Culture,out at) || at<0 || at>MaximumElapsed ||
                        !Enum.TryParse(Field(row,metric),true,out measure) || (int)measure<0 || measure>=Metric.Count ||
                        !double.TryParse(Field(row,value),NumberStyles.Float,Culture,out reading) || double.IsNaN(reading) || double.IsInfinity(reading) ||
                        (segmentText.Length>0 && !int.TryParse(segmentText,NumberStyles.Integer,Culture,out part)))
                        throw InvalidRow(line);

                    DateTimeOffset timestamp;
                    DateTime? started=null;
                    if(DateTimeOffset.TryParse(Field(row,utc),Culture,DateTimeStyles.AssumeUniversal,out timestamp) &&
                        at <= timestamp.UtcDateTime.Ticks / TimeSpan.TicksPerMillisecond)
                        started=timestamp.UtcDateTime.AddTicks(-at*TimeSpan.TicksPerMillisecond);
                    yield return new CsvPoint {Link=linkId,Metric=measure,Started=started,
                        Sample=new Sample(at,reading,part,null,null,0)};
                }
            }
        }

        static string[] ReadFields(TextFieldParser input)
        {
            try {return input.ReadFields();}
            catch(MalformedLineException error) {throw InvalidRow(error.LineNumber);}
        }

        static InvalidDataException InvalidRow(long line)
        {return new InvalidDataException("CSV 第 "+line.ToString(Culture)+" 行的数据格式有误");}

        static int Column(string[] fields,string name)
        { return fields==null?-1:Array.FindIndex(fields,field=>string.Equals(field,name,StringComparison.OrdinalIgnoreCase)); }

        static string Field(string[] fields,int index)
        { return index<0||index>=fields.Length?"":fields[index]; }
    }
}
