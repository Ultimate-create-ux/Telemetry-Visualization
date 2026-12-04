using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;

namespace Telemetry
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool automation=args.Length>=2 && (args[0]=="--preview"||args[0]=="--selftest"||args[0]=="--probe");
            try
            {
                if(automation && args[0]=="--selftest")
                {File.WriteAllText(args[1],Verification.Check(System.IO.Path.GetDirectoryName(args[1])));return 0;}
                if(automation && args[0]=="--probe" && args.Length==4)
                {File.WriteAllText(args[1],Verification.Probe(args[2],args[3]));return 0;}
                var app=new Application {ShutdownMode=ShutdownMode.OnMainWindowClose};
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Telemetry.Theme.xaml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
                if(automation && args[0]=="--preview")
                {
                    var preview=new Dashboard(true);
                    preview.SavePreview(args[1], args.Length > 2 ? args[2] : "home");preview.Close();
                    return 0;
                }
                return app.Run(new Dashboard(args.Contains("--demo")));
            }
            catch(Exception ex)
            {
                if(automation){File.WriteAllText(args[1]+".error.txt",ex.ToString());return 1;}
                MessageBox.Show(ex.Message,"双链路遥测",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }

    sealed class DemoSource
    {
        readonly Engine engine;
        readonly long[] next=new long[2];
        long start;
        byte sequence;
        public const int LrDelay=126;

        public DemoSource(Engine engine)
        {
            this.engine=engine;
            for(int link=0;link<2;link++) engine.Transition(link,"",true,"模拟",true);
            start=Clock.Now;
            next[0]=start;
            next[1]=start+LrDelay;
        }

        static void Store(byte[] target,int offset,byte[] bytes)
        {Buffer.BlockCopy(bytes,0,target,offset,bytes.Length);}

        public void Tick(long now)
        {
            while(Math.Min(next[0],next[1])<=now)
            {
                int i=next[0]<=next[1]?0:1;
                long at=next[i];
                next[i]+=100;
                uint boot=(uint)(at-start-i*LrDelay+1000);
                if(i==1 && (boot/100)%173>=139 && (boot/100)%173<=150)continue;
                double t=(boot-1000)/1000.0;
                var attitude=new byte[28];
                Store(attitude,0,BitConverter.GetBytes(boot));
                Store(attitude,4,BitConverter.GetBytes((float)(.18*Math.Sin(t*.8)+.035*Math.Sin(t*2.1))));
                Store(attitude,8,BitConverter.GetBytes((float)(-.05+.08*Math.Sin(t*.42))));
                Store(attitude,12,BitConverter.GetBytes((float)(2.1+.12*Math.Sin(t*.55))));
                var imu=new byte[22];
                Store(imu,0,BitConverter.GetBytes(boot));
                Store(imu,4,BitConverter.GetBytes((short)(Math.Sin(t*2)*62)));
                Store(imu,6,BitConverter.GetBytes((short)(Math.Cos(t*2)*45)));
                Store(imu,8,BitConverter.GetBytes((short)(-1010+Math.Sin(t*3.1)*25+Math.Cos(t*5.5)*9+Math.Sin(t*.93)*14)));
                if(boot%1000==0)
                {
                    Send(i,0,new byte[]{0,0,0,0,2,3,129,4,3},at);
                    var position=new byte[28];Store(position,0,BitConverter.GetBytes(boot));
                    Store(position,16,BitConverter.GetBytes((int)(24000+17500*Math.Sin(t*.14)+7000*Math.Cos(t*.20))));
                    Store(position,20,BitConverter.GetBytes((short)(270+Math.Sin(t*.28)*48)));
                    Send(i,33,position,at);
                    var status=new byte[31];Store(status,14,BitConverter.GetBytes((ushort)(16800-Math.Min(2800,t*15))));
                    Store(status,16,BitConverter.GetBytes((short)880));status[30]=85;Send(i,1,status,at);
                }
                Send(i,30,attitude,at);
                Send(i,26,imu,at);
            }
        }

        void Send(int i,int id,byte[] data,long at)
        {
            var frame=MavReader.Frame(id,data,sequence++);
            engine.Receive(i,frame,frame.Length,at);
        }
    }
}
