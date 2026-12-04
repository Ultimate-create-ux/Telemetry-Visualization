using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Telemetry
{
    sealed class Dashboard : Window
    {
        readonly Engine engine=new Engine();
        readonly string baseFolder, prefsPath, recordings;
        readonly Preferences config;
        readonly DispatcherTimer timer;
        readonly Grid root=new Grid(), pages=new Grid(), settingsCover=new Grid();
        readonly FrameworkElement[] views=new FrameworkElement[3];
        readonly List<FrameworkElement>[] sections =
            { new List<FrameworkElement>(), new List<FrameworkElement>(), new List<FrameworkElement>() };
        FrameworkElement header;
        bool entranceReady;
        bool AnimationsEnabled { get { return !config.FollowSystemAnimations || SystemParameters.ClientAreaAnimation; } }
        readonly Button[] pagesNav=new Button[3], attitudeChoices=new Button[2], portAction=new Button[2];
        readonly ComboBox[] portSelect=new ComboBox[2], baudSelect=new ComboBox[2], metricsSelect=new ComboBox[3];
        readonly TextBlock[] metricUnits = new TextBlock[3];
        readonly TextBlock[,] linkNumbers=new TextBlock[2,3];
        readonly TextBlock[] linkState=new TextBlock[2], diagnostics=new TextBlock[2], attitudeValues=new TextBlock[3];
        readonly Ellipse[] statusDots=new Ellipse[2];
        readonly Plot[][] charts={new Plot[3],new Plot[3],new Plot[3]};
        readonly Horizon horizon=new Horizon();
        readonly TextBlock attitudeState=Label("",13,true), flightMode=Label("—",15),
            arrival=Label("—",15), banner=Label("",13), playbackText=Label("",15), emptyFlights=Label("暂无记录",15,true);
        readonly Button record, simulate, playback, import, export;
        readonly Grid playbackIcon=new Grid {Width=18,Height=18,IsHitTestVisible=false};
        readonly System.Windows.Shapes.Path playGlyph=new System.Windows.Shapes.Path
            {Data=Geometry.Parse("M 5,2 L 16,9 L 5,16 Z"),Fill=Ink};
        readonly System.Windows.Shapes.Path pauseGlyph=new System.Windows.Shapes.Path
            {Data=Geometry.Parse("M 4,3 H 8 V 15 H 4 Z M 10,3 H 14 V 15 H 10 Z"),Fill=Ink,Opacity=0};
        readonly Slider scrub=new Slider {Minimum=0,Maximum=1,Height=24,VerticalAlignment=VerticalAlignment.Center,IsMoveToPointEnabled=true};
        readonly StackPanel flightList=new StackPanel();
        readonly ComboBox relayChoices=new ComboBox(), speeds=new ComboBox();
        readonly ComboBox[] playbackSelectors=new ComboBox[3];
        readonly RowDefinition[] playbackRows=new RowDefinition[3];
        readonly Border[] playbackPanels=new Border[3];
        readonly TextBlock[] playbackNames=new TextBlock[3], playbackUnits=new TextBlock[3];
        readonly Meter[] playbackMetrics={Meter.All[(int)Metric.Roll],Meter.All[(int)Metric.RelativeAltitude],Meter.All[(int)Metric.Az]};
        static readonly Meter HiddenMetric=new Meter(Metric.Count,"不显示","","");
        static readonly double[] PlaybackRates={0.5,1,2,5,10};
        readonly TextBox relayPort=new TextBox {FontSize=15,MinHeight=34,Width=75,Padding=new Thickness(5)};
        FlightReplay replay;
        FlightFile selectedFlight;
        FlightListItem renamingFlight;
        bool refreshAfterRename;
        Task seekTask=Task.FromResult(0);
        DemoSource demo;
        bool freeze, split, playing, playbackIconPlaying, seeking, scrubSync, updatingScrub, busyRecord, importing, exporting,
            changingGroup, changingPlaybackMetrics, exiting;
        int currentPage, source, group;
        readonly int[] ranges={30,30,30};
        readonly long?[] cursors=new long?[3];
        readonly Button[][] rangeChoices={new Button[3],new Button[3],new Button[3]};
        readonly Button[] groups=new Button[4];
        readonly Metric[] homeMetrics={Metric.Roll,Metric.RelativeAltitude,Metric.Az};
        static readonly string[] GroupNames={"姿态","IMU","飞行","链路"};
        static readonly Metric[][] GroupDefaults =
        {
            new[] { Metric.Roll, Metric.Pitch, Metric.Yaw },
            new[] { Metric.Ax, Metric.Ay, Metric.Az },
            new[] { Metric.RelativeAltitude, Metric.GroundSpeed, Metric.Climb },
            new[] { Metric.AttitudeRate, Metric.FrameRate, Metric.BytesRate }
        };
        readonly Metric[][] comparisonChoices = GroupDefaults.Select(group => (Metric[])group.Clone()).ToArray();
        int flightRequest;
        long frozen, lastTick, bannerUntil, nextCompare;
        string sessionNotice;
        static readonly Brush Ink=Theme<Brush>("Ink"), Muted=Theme<Brush>("Muted"), Paper=Theme<Brush>("Paper"),
            Surface=Theme<Brush>("Surface"), Line=Theme<Brush>("Line"), Accent=Theme<Brush>("Accent");
        static readonly Brush Quiet=Graphics.Color("#E7E9DE"), White=Graphics.Color("#FFFFFF");

        public Dashboard(bool demonstration)
        {
            string overrideFolder=Environment.GetEnvironmentVariable("DRONE_TELEMETRY_HOME");
            baseFolder=string.IsNullOrWhiteSpace(overrideFolder)?
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DualLinkTelemetry"):overrideFolder;
            prefsPath=System.IO.Path.Combine(baseFolder,"ports.txt");
            recordings=System.IO.Path.Combine(baseFolder,"Flights");
            config=Preferences.Load(prefsPath);
            Title="双链路遥测";Width=1370;Height=850;MinWidth=1030;MinHeight=670;
            Background=Paper;FontFamily=InterfaceFont.Family;
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            UseLayoutRounding=true;SnapsToDevicePixels=true;
            root.ClipToBounds = true;
            pages.ClipToBounds = true;
            root.RowDefinitions.Add(new RowDefinition {Height=new GridLength(65)});
            root.RowDefinitions.Add(new RowDefinition());
            var backdrop = new FrostedBackdrop();
            Grid.SetRowSpan(backdrop, 2);
            root.Children.Add(backdrop);
            Content=root;
            SourceInitialized += (s, e) => backdrop.EnableAcrylic(this);
            Loaded += (s, e) =>
            {
                if (entranceReady) return;
                entranceReady = true;
                if (!AnimationsEnabled) return;
                EntranceMotion.Slide(header, 0);
                EntranceMotion.Select(pagesNav[currentPage], 88);
                AnimatePage(currentPage, 1);
            };

            record=CreateButton("开始录制",async ()=>await ToggleRecording());
            simulate=CreateButton("开启模拟",ToggleDemo);
            playback=CreateButton("播放",TogglePlayback);
            playbackIcon.Children.Add(playGlyph);
            playbackIcon.Children.Add(pauseGlyph);
            playback.Content=playbackIcon;
            playback.Padding=new Thickness(9,5,9,5);
            playback.ToolTip="播放";
            System.Windows.Automation.AutomationProperties.SetName(playback,"播放");
            import=CreateButton("导入 CSV",async ()=>await ImportFlight());
            export=CreateButton("导出 CSV",async ()=>await ExportFlight());
            header = Header();
            Add(root, header, 0);Add(root,pages,1);
            views[0]=BuildHome();views[1]=BuildComparison();views[2]=BuildFlights();
            foreach(var view in views) pages.Children.Add(view);
            BuildSettings();
            Grid.SetRowSpan(settingsCover,2);root.Children.Add(settingsCover);
            var behindDrawer = new BlurEffect { Radius = 10, RenderingBias = RenderingBias.Performance };
            settingsCover.IsVisibleChanged += (s, e) =>
            {
                var blur = settingsCover.IsVisible ? behindDrawer : null;
                header.Effect = blur;
                pages.Effect = blur;
            };
            banner.Visibility=Visibility.Collapsed;
            var notice=Card(banner,new Thickness(16,8,16,8));
            notice.VerticalAlignment=VerticalAlignment.Bottom;notice.HorizontalAlignment=HorizontalAlignment.Center;
            notice.Margin=new Thickness(0,0,0,16);notice.IsHitTestVisible=false;notice.Visibility=Visibility.Collapsed;
            Grid.SetRowSpan(notice,2);root.Children.Add(notice);
            ApplyComparison(0);ShowPage(0);
            if(demonstration) ToggleDemo();
            else if(config.Relay>0)
            {
                try {engine.Relay(config.Relay-1,config.RelayPort);}
                catch(SocketException) {}
            }
            timer=new DispatcherTimer(DispatcherPriority.Render) {Interval=TimeSpan.FromMilliseconds(50)};
            timer.Tick+=(s,e)=>Tick();timer.Start();
            Closing+=(s,e)=>Release();
            PreviewKeyDown+=(s,e)=>
            {
                if(settingsCover.Visibility==Visibility.Visible)
                {
                    if(e.Key==Key.Escape){settingsCover.Visibility=Visibility.Collapsed;e.Handled=true;}
                    return;
                }
                if(e.Key!=Key.F2||currentPage!=2||renamingFlight!=null)return;
                var items=flightList.Children.OfType<FlightListItem>();
                var item=items.FirstOrDefault(row=>row.IsKeyboardFocusWithin)??
                    items.FirstOrDefault(row=>Selector.GetIsSelected(row.OpenButton));
                if(item!=null){BeginFlightRename(item);e.Handled=true;}
            };
            PreviewMouseDown+=(s,e)=>
            {
                if(renamingFlight!=null&&!renamingFlight.Editor.IsMouseOver)EndFlightRename(true);
            };
        }

        static T Theme<T>(string key) where T:class {return (T)Application.Current.FindResource(key);}
        static void Text(TextBlock target,string value) {if(target.Text!=value)target.Text=value;}
        static TextBlock Label(string value,int size=15,bool quiet=false,bool heavy=false)
        { return new TextBlock {Text=value,FontSize=size,Foreground=quiet?Muted:Ink,FontWeight=heavy?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center}; }
        static StackPanel Horizontal(params UIElement[] items)
        {
            var panel=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            foreach(var item in items)panel.Children.Add(item);
            return panel;
        }
        static void Add(Grid grid,UIElement child,int row,int column=0)
        {Grid.SetRow(child,row);Grid.SetColumn(child,column);grid.Children.Add(child);}
        static void Row(Grid grid,double height)
        {grid.RowDefinitions.Add(new RowDefinition {Height=height>0?new GridLength(height):new GridLength(1,GridUnitType.Star)});}
        static void Col(Grid grid,double value,GridUnitType unit=GridUnitType.Star)
        {grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(value,unit)});}
        static Border Card(UIElement child,Thickness pad)
        {
            return new Border {Background=Surface,BorderBrush=Line,BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(16),Child=child,Padding=pad};
        }
        static Button CreateButton(string title,Action action)
        {
            var b=new Button {Content=title};
            b.Click+=(s,e)=>action();return b;
        }
        static void Select(Button b,bool selected)
        {if(Selector.GetIsSelected(b)!=selected)Selector.SetIsSelected(b,selected);}
        static string Decimal(double n,string format="0.0")
        {return n.ToString(format,CultureInfo.InvariantCulture);}
        static string Duration(long ms)
        {
            var t=TimeSpan.FromMilliseconds(Math.Max(0,ms));
            return t.TotalHours>=1?((long)t.TotalHours).ToString("00",CultureInfo.InvariantCulture)+t.ToString(@"\:mm\:ss"):
                t.ToString(@"mm\:ss");
        }

        FrameworkElement Header()
        {
            var content=new Grid {Margin=new Thickness(20,0,20,0)};
            Col(content,1);Col(content,1,GridUnitType.Auto);Col(content,1);
            var icon=new Border {Width=31,Height=31,Background=Theme<Brush>("DarkRaised"),CornerRadius=new CornerRadius(9)};
            icon.Child=new PathIcon();
            var title=Label("双链路遥测",18,false,true);title.Margin=new Thickness(9,0,0,0);
            Add(content,Horizontal(icon,title),0);
            string[] nav={"实时总览","曲线对比","飞行记录"};
            for(int i=0;i<3;i++){int page=i;pagesNav[i]=CreateButton(nav[i],()=>ShowPage(page));}
            Add(content,Horizontal(pagesNav),0,1);
            var status=CreateButton("连接设置",OpenSettings);
            Add(content,Horizontal(status,record).AtRight(),0,2);
            return new Border{Background=Surface,BorderBrush=Line,BorderThickness=new Thickness(0,0,0,1),Child=content};
        }

        sealed class PathIcon : FrameworkElement
        {
            protected override void OnRender(DrawingContext dc)
            {
                Graphics.Path(dc,null,Graphics.Stroke(Accent,1.6),new Point(6,16),new Point(10,16),new Point(13,11),
                    new Point(17,20),new Point(21,14),new Point(25,14));
            }
        }

        FrameworkElement BuildHome()
        {
            var page=new Grid{Margin=new Thickness(20,18,20,20)};Row(page,127);Row(page,12);Row(page,0);
            var linkCards=new Grid();Col(linkCards,1);Col(linkCards,12,GridUnitType.Pixel);Col(linkCards,1);
            Add(linkCards, Register(0, LinkTile(0, "433 MHz")), 0, 0);
            Add(linkCards, Register(0, LinkTile(1, "2.4 GHz")), 0, 2);
            Add(page,linkCards,0);
            var content=new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(32,GridUnitType.Star),MinWidth=295});
            Col(content,12,GridUnitType.Pixel);
            content.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(68,GridUnitType.Star),MinWidth=570});
            Add(content, Register(0, AttitudeTile()), 0, 0);
            var divider=new GridSplitter {Width=10,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Stretch,
                ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext,Background=Brushes.Transparent};
            Add(content,divider,0,1);
            Add(content, PlotCard(0), 0, 2);
            Add(page,content,2);
            return page;
        }

        FrameworkElement LinkTile(int link,string frequency)
        {
            var tile=new Grid();Row(tile,38);Row(tile,0);
            var title=Label(Engine.Names[link],18,false,true);
            var frequencyLabel=Label(frequency,13,true);frequencyLabel.Margin=new Thickness(10,1,0,0);
            Add(tile,Horizontal(title,frequencyLabel),0);
            statusDots[link]=new Ellipse{Width=9,Height=9,Fill=Quiet,Stroke=Line,StrokeThickness=1,Margin=new Thickness(0,0,6,0)};
            linkState[link]=Label("未连接",13,true);
            var details=CreateButton("›",OpenSettings);details.Padding=new Thickness(8,1,8,3);details.MinHeight=26;
            details.Margin=new Thickness(10,0,0,0);details.ToolTip=Engine.Names[link]+" 连接设置";
            Add(tile,Horizontal(statusDots[link],linkState[link],details).AtRight(),0);
            var readings=new Grid();Col(readings,1);Col(readings,1);Col(readings,1);
            string[] names={"姿态接收频率","距上次姿态","接收吞吐"};
            for(int j=0;j<3;j++)
            {
                linkNumbers[link,j]=Label("—",26,false,true);
                var readout=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
                readout.Children.Add(linkNumbers[link,j]);readout.Children.Add(Label(names[j],13,true));
                Add(readings,new Border {Child=readout,BorderBrush=Line,BorderThickness=new Thickness(j==0?0:1,0,0,0),Padding=new Thickness(j==0?0:14,0,0,0)},0,j);
            }
            Add(tile,readings,1);return Card(tile,new Thickness(16,8,16,12));
        }

        FrameworkElement AttitudeTile()
        {
            var card=new Grid();Row(card,45);Row(card,0);Row(card,65);Row(card,35);
            Add(card,Label("姿态",18,false,true),0);
            for(int i=0;i<2;i++)
            {
                int id=i;
                attitudeChoices[i]=CreateButton(Engine.Names[i],()=>{source=id;Select(attitudeChoices[0],id==0);Select(attitudeChoices[1],id==1);});
                attitudeChoices[i].Padding=new Thickness(10,4,10,4);
            }
            Select(attitudeChoices[0],true);Add(card,Horizontal(attitudeChoices).AtRight(),0);
            Add(card,horizon,1);
            var values=new Grid();Col(values,1);Col(values,1);Col(values,1);
            string[] names={"横滚","俯仰","航向"};
            for(int i=0;i<3;i++)
            {
                attitudeValues[i]=Label("—",26,false,true);attitudeValues[i].HorizontalAlignment=HorizontalAlignment.Center;
                var label=Label(names[i],13,true);label.HorizontalAlignment=HorizontalAlignment.Center;
                var block=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                block.Children.Add(attitudeValues[i]);block.Children.Add(label);Add(values,block,0,i);
            }
            Add(card,values,2);
            flightMode.HorizontalAlignment=HorizontalAlignment.Right;
            Add(card,attitudeState,3);Add(card,flightMode,3);
            return Card(card,new Thickness(16,9,16,9));
        }

        UIElement Legend()
        {
            var left=new Line{X1=0,X2=22,Y1=0,Y2=0,Stroke=Graphics.Ink,StrokeThickness=2,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
            var right=new Line{X1=0,X2=22,Y1=0,Y2=0,Stroke=Graphics.Grey,StrokeThickness=2,StrokeDashArray=new DoubleCollection {3,2},VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(13,0,5,0)};
            return Horizontal(left,Label("X7",13),right,Label("LR24-F",13));
        }

        FrameworkElement PlotCard(int page)
        {
            const double headerHeight = 45;
            var padding = new Thickness(16, 8, 16, 10);
            var header=new Grid { Height = headerHeight, VerticalAlignment = VerticalAlignment.Top };
            Col(header,1);Col(header,1,GridUnitType.Auto);Col(header,1);
            Add(header,Label(page==0?"关键曲线":page==1?"曲线":"回放曲线",18,false,true),0);
            Add(header,Legend(),0,1);
            int[] seconds={10,30,120};
            for(int i=0;i<3;i++)
            {
                int index=i,n=seconds[i];
                rangeChoices[page][i]=CreateButton(n+" s",()=>{ranges[page]=n;for(int j=0;j<3;j++)Select(rangeChoices[page][j],j==index);});
                rangeChoices[page][i].Padding=new Thickness(9,3,9,3);
                Select(rangeChoices[page][i],i==1);
            }
            Add(header,Horizontal(rangeChoices[page]).AtRight(),0,2);
            var card = new Grid();
            card.Children.Add(Register(page, Card(header, padding)));
            var rows = new Grid { Margin = new Thickness(padding.Left + 1, padding.Top + 1 + headerHeight,
                padding.Right + 1, padding.Bottom + 1) };
            card.Children.Add(rows);
            for(int i=0;i<3;i++)
            {
                Row(rows, 0);
                int index=i;
                var row=new Grid();Col(row,page==1?174:102,GridUnitType.Pixel);Col(row,1);
                UIElement label;
                var plot=new Plot{Metric=homeMetrics[i],Margin=new Thickness(0,0,0,0)};
                plot.Hover=at=>cursors[page]=at;
                charts[page][i]=plot;
                if(page==1)
                {
                    var select = new ComboBox { DisplayMemberPath = "Name", Margin = new Thickness(0, 0, 7, 0) };
                    System.Windows.Automation.AutomationProperties.SetName(select, "曲线 " + (index + 1) + " 指标");
                    metricsSelect[i] = select;
                    metricUnits[i] = Label("", 13, true);
                    metricUnits[i].Margin = new Thickness(11, 4, 0, 0);
                    select.SelectionChanged += (s, e) =>
                    {
                        var meter = select.SelectedItem as Meter;
                        if (changingGroup || meter == null) return;
                        comparisonChoices[group][index] = meter.Id;
                        SetComparisonMetric(index, meter);
                    };
                    var selector = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    selector.Children.Add(select);
                    selector.Children.Add(metricUnits[i]);
                    label = selector;
                }
                else
                {
                    var meter=Meter.All[(int)plot.Metric];
                    var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                    var name=Label(meter.Name,15,false,true);
                    var unit=Label(meter.Unit,13,true);
                    if(page==2)
                    {
                        name.TextWrapping=TextWrapping.Wrap;
                        name.Margin=new Thickness(0,0,4,0);
                        playbackNames[i]=name;
                        playbackUnits[i]=unit;
                    }
                    stack.Children.Add(name);stack.Children.Add(unit);
                    label=stack;
                }
                Add(row,label,0,0);Add(row,plot,0,1);
                var box=new Border {BorderThickness=new Thickness(0,1,0,0),BorderBrush=Line,Child=row};
                if(page==2)
                {
                    playbackRows[i]=rows.RowDefinitions[i];
                    playbackPanels[i]=box;
                }
                Add(rows, Register(page, box), i);
            }
            return card;
        }

        FrameworkElement BuildComparison()
        {
            var page=new Grid{Margin=new Thickness(20,15,20,20)};Row(page,50);Row(page,12);Row(page,0);
            var bar=new Grid();
            for(int i=0;i<4;i++){int index=i;groups[i]=CreateButton(GroupNames[i],()=>ApplyComparison(index));}
            Add(bar,Horizontal(groups),0);
            Button overlay=null,freezeButton=null;
            overlay=CreateButton("上下分栏",()=>{split=!split;overlay.Content=split?"叠加显示":"上下分栏";Select(overlay,split);});
            freezeButton=CreateButton("暂停滚动",()=>{freeze=!freeze;frozen=Clock.Now;freezeButton.Content=freeze?"回到实时":"暂停滚动";Select(freezeButton,freeze);});
            var delta=Label("同样本到达差",13,true); delta.Margin=new Thickness(0,0,6,0);
            arrival.Margin=new Thickness(0,0,12,0);
            Add(bar,Horizontal(delta,arrival,overlay,freezeButton).AtRight(),0);
            Add(page, Register(1, bar), 0);
            Add(page, PlotCard(1), 2);
            return page;
        }

        void ApplyComparison(int selected)
        {
            group=selected;
            for(int i=0;i<4;i++)Select(groups[i],i==selected);
            var preferred = GroupDefaults[group];
            var meters = preferred.Select(id => Meter.All[(int)id])
                .Concat(Meter.All.Where(meter => meter.Group == GroupNames[group] && !preferred.Contains(meter.Id)))
                .ToArray();
            changingGroup = true;
            for (int i = 0; i < metricsSelect.Length; i++)
            {
                var meter = Meter.All[(int)comparisonChoices[group][i]];
                metricsSelect[i].ItemsSource = meters;
                metricsSelect[i].SelectedItem = meter;
                SetComparisonMetric(i, meter);
            }
            changingGroup = false;
        }

        void SetComparisonMetric(int index, Meter meter)
        {
            var plot = charts[1][index];
            plot.Metric = meter.Id;
            plot.InvalidateVisual();
            Text(metricUnits[index], meter.Unit);
            metricUnits[index].Visibility = meter.Unit.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        FrameworkElement BuildFlights()
        {
            var page=new Grid{Margin=new Thickness(20,18,20,20)};Col(page,286,GridUnitType.Pixel);Col(page,12,GridUnitType.Pixel);Col(page,1);
            var list=new Grid();Row(list,46);Row(list,0);
            Add(list,Label("记录",18,false,true),0);
            Add(list,CreateButton("刷新",async ()=>await RefreshFlights()).AtRight(),0);
            var scroll=new ScrollViewer{Content=flightList,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,FocusVisualStyle=null};
            Add(list,scroll,1);Add(page, Register(2, Card(list, new Thickness(13,5,13,12))), 0, 0);
            var workspace=new Grid();Row(workspace,49);Row(workspace,0);Row(workspace,48);
            var bar=new Grid();
            Col(bar,1,GridUnitType.Auto);
            var metricLabel=Label("回放指标",13,true);
            metricLabel.Margin=new Thickness(3,0,8,0);
            Add(bar,metricLabel,0);
            for(int i=0;i<playbackSelectors.Length;i++)
            {
                int slot=i;
                Col(bar,1);
                var select=new ComboBox {DisplayMemberPath="Name",Margin=new Thickness(0,0,7,0),
                    VerticalAlignment=VerticalAlignment.Center};
                System.Windows.Automation.AutomationProperties.SetName(select,"回放指标 "+(i+1));
                select.SelectionChanged+=(s,e)=>
                {
                    var meter=select.SelectedItem as Meter;
                    if(changingPlaybackMetrics||meter==null)return;
                    playbackMetrics[slot]=meter;
                    UpdatePlaybackMetrics();
                };
                playbackSelectors[i]=select;
                Add(bar,select,0,i+1);
            }
            Add(workspace, Register(2, bar), 0);
            Add(workspace, PlotCard(2), 1);
            UpdatePlaybackMetrics();
            var bottom=new Grid();
            Col(bottom,1,GridUnitType.Auto);Col(bottom,1,GridUnitType.Auto);Col(bottom,1);
            Col(bottom,71,GridUnitType.Pixel);Col(bottom,1,GridUnitType.Auto);
            playbackText.Text="00:00 / 00:00";
            playbackText.Margin=new Thickness(2,0,0,0);
            scrub.Margin=new Thickness(12,0,9,0);
            System.Windows.Automation.AutomationProperties.SetName(scrub,"播放进度");
            scrub.PreviewMouseLeftButtonDown+=(s,e)=>{updatingScrub=true;playing=false;};
            scrub.PreviewMouseLeftButtonUp+=async (s,e)=>{updatingScrub=false;await Seek((long)scrub.Value);};
            scrub.LostMouseCapture+=async (s,e)=>{if(updatingScrub){updatingScrub=false;await Seek((long)scrub.Value);}};
            scrub.PreviewKeyUp+=async (s,e)=>await Seek((long)scrub.Value);
            speeds.ItemsSource=PlaybackRates.Select(rate=>Decimal(rate,"0.##")+"×").ToArray();
            speeds.SelectedIndex=1;speeds.Margin=new Thickness(0,5,0,5);
            System.Windows.Automation.AutomationProperties.SetName(speeds,"播放速度");
            Add(bottom,playback,0,0);Add(bottom,playbackText,0,1);Add(bottom,scrub,0,2);
            Add(bottom,speeds,0,3);Add(bottom,Horizontal(import,export),0,4);
            Add(workspace, Register(2, bottom), 2);
            Add(page,workspace,0,2);return page;
        }

        void UpdatePlaybackMetrics()
        {
            changingPlaybackMetrics=true;
            for(int i=0;i<playbackMetrics.Length;i++)
            {
                var meter=playbackMetrics[i];
                var selector=playbackSelectors[i];
                selector.ItemsSource=new[]{HiddenMetric}.Concat(Meter.All.Where(option=>
                    option==meter||!playbackMetrics.Contains(option))).ToArray();
                selector.SelectedItem=meter;
                bool visible=meter!=HiddenMetric;
                playbackRows[i].Height=visible?new GridLength(1,GridUnitType.Star):new GridLength(0);
                playbackPanels[i].Visibility=visible?Visibility.Visible:Visibility.Collapsed;
                if(!visible)continue;
                charts[2][i].Metric=meter.Id;
                Text(playbackNames[i],meter.Name);
                Text(playbackUnits[i],meter.Unit);
                playbackUnits[i].Visibility=meter.Unit.Length==0?Visibility.Collapsed:Visibility.Visible;
            }
            changingPlaybackMetrics=false;
        }

        void BuildSettings()
        {
            settingsCover.Visibility=Visibility.Collapsed;
            var veil=new Border {Background=Graphics.Color("#330D100C")};
            veil.MouseLeftButtonDown+=(s,e)=>settingsCover.Visibility=Visibility.Collapsed;
            settingsCover.Children.Add(veil);
            var inner=new StackPanel {Margin=new Thickness(0,0,6,0)};
            var header=new Grid {Margin=new Thickness(0,0,0,9)};
            Add(header,Label("连接设置",18,false,true),0);
            Add(header,CreateButton("关闭",()=>settingsCover.Visibility=Visibility.Collapsed).AtRight(),0);
            inner.Children.Add(header);
            for(int i=0;i<2;i++)
            {
                int link=i;
                var card=new StackPanel();
                card.Children.Add(Label(Engine.Names[i],18,false,true));
                var row=new Grid {Margin=new Thickness(0,9,0,0)};
                Col(row,1);Col(row,105,GridUnitType.Pixel);
                portSelect[i]=new ComboBox {Margin=new Thickness(0,0,8,0),ToolTip="串口"};
                baudSelect[i]=new ComboBox {ItemsSource=new[]{9600,19200,38400,57600,115200,230400,460800,921600},SelectedItem=config.Ports[i].Baud,ToolTip="波特率"};
                Add(row,portSelect[i],0,0);Add(row,baudSelect[i],0,1);card.Children.Add(row);
                diagnostics[i]=Label("未连接",13,true);diagnostics[i].TextWrapping=TextWrapping.Wrap;
                diagnostics[i].Margin=new Thickness(0,9,0,6);card.Children.Add(diagnostics[i]);
                portAction[i]=CreateButton("连接",async ()=>await ToggleConnect(link)).AtRight();
                card.Children.Add(portAction[i]);
                var panel=Card(card,new Thickness(13,11,13,10));panel.Margin=new Thickness(0,0,0,10);inner.Children.Add(panel);
            }
            var relayCard=new StackPanel();
            relayCard.Children.Add(Label("Mission Planner 本地转发",15,false,true));
            var relayRow=new Grid {Margin=new Thickness(0,8,0,0)};
            Col(relayRow,1);Col(relayRow,85,GridUnitType.Pixel);
            relayChoices.ItemsSource=new[]{"关闭","X7","LR24-F"};relayChoices.SelectedIndex=config.Relay;
            relayChoices.Margin=new Thickness(0,0,8,0);relayPort.Text=config.RelayPort.ToString(CultureInfo.InvariantCulture);relayPort.ToolTip="本机 UDP 端口";
            Add(relayRow,relayChoices,0);Add(relayRow,relayPort,0,1);relayCard.Children.Add(relayRow);
            var relaySave=CreateButton("应用转发",ApplyRelay).AtRight();
            relayCard.Children.Add(relaySave);
            inner.Children.Add(Card(relayCard,new Thickness(13,11,13,10)));
            var settingsBar=new Grid {Margin=new Thickness(0,9,0,0)};
            Add(settingsBar,CreateButton("刷新串口",LoadPorts),0);
            ((Button)settingsBar.Children[0]).HorizontalAlignment=HorizontalAlignment.Left;
            Add(settingsBar,simulate.AtRight(),0);
            inner.Children.Add(settingsBar);
            var motion = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            Col(motion, 1);Col(motion, 147, GridUnitType.Pixel);
            var animationOptions = new ComboBox { ItemsSource = new[]{"开启", "跟随 Windows"},
                SelectedIndex = config.FollowSystemAnimations ? 1 : 0 };
            System.Windows.Automation.AutomationProperties.SetName(animationOptions, "页面动画");
            animationOptions.SelectionChanged += (s, e) =>
            {
                config.FollowSystemAnimations = animationOptions.SelectedIndex == 1;
                if (!AnimationsEnabled)
                {
                    EntranceMotion.Reset(header);
                    EntranceMotion.Reset(pagesNav[currentPage]);
                    foreach (var section in sections[currentPage]) EntranceMotion.Reset(section);
                }
                SaveConfig();
            };
            Add(motion, Label("页面动画", 15), 0);
            Add(motion, animationOptions, 0, 1);
            inner.Children.Add(motion);
            var scroller=new ScrollViewer{Content=inner,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
            var panelBorder=Card(scroller,new Thickness(15));
            panelBorder.Width=415;
            panelBorder.Background=Theme<Brush>("PopupGlass");
            panelBorder.Margin=new Thickness(0,10,10,10);panelBorder.HorizontalAlignment=HorizontalAlignment.Right;
            panelBorder.Effect=new DropShadowEffect {BlurRadius=27,ShadowDepth=4,Opacity=.22,Direction=180,Color=Colors.Black};
            settingsCover.Children.Add(panelBorder);
        }

        FrameworkElement Register(int page, FrameworkElement section)
        {
            sections[page].Add(section);
            return section;
        }

        void AnimatePage(int page, int first)
        {
            for (int i = 0; i < sections[page].Count; i++)
                EntranceMotion.Slide(sections[page][i], first + i);
        }

        void ShowPage(int page)
        {
            if (entranceReady && currentPage == page) return;
            if (entranceReady)
            {
                views[currentPage].Visibility = Visibility.Collapsed;
                foreach (var section in sections[currentPage]) EntranceMotion.Reset(section);
                EntranceMotion.Reset(pagesNav[currentPage]);
                if (AnimationsEnabled)
                {
                    AnimatePage(page, 0);
                    EntranceMotion.Select(pagesNav[page]);
                }
            }
            currentPage = page;
            for (int i = 0; i < views.Length; i++)
            {
                views[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
                Select(pagesNav[i], i == page);
            }
            if (page == 2) { var ignored = RefreshFlights(); }
        }

        void OpenSettings() {LoadPorts();settingsCover.Visibility=Visibility.Visible;}

        void LoadPorts()
        {
            var ports=PortChoice.ListPorts();
            for(int i=0;i<2;i++)
            {
                var previous=portSelect[i].SelectedItem as PortChoice;
                string id=previous==null?config.Ports[i].Identity:previous.Identity;
                string name=previous==null?config.Ports[i].Name:previous.Name;
                var choice=id.Length>0?ports.FirstOrDefault(p=>string.Equals(p.Identity,id,StringComparison.OrdinalIgnoreCase))
                    :ports.FirstOrDefault(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
                var options=ports.ToList();
                options.Insert(0,new PortChoice {Name="",Identity="",Label="选择串口"});
                if(choice==null && name.Length>0)
                {
                    choice=new PortChoice {Name=name,Identity=id,Label=name+" · 未检测到"};
                    options.Add(choice);
                }
                portSelect[i].ItemsSource=options;portSelect[i].SelectedItem=choice??options[0];
            }
        }

        async Task ToggleConnect(int link)
        {
            if(demo!=null){Announce("请先结束模拟");return;}
            var reader=engine.Inputs[link];
            if(reader.Active) {await reader.Stop();return;}
            var port=portSelect[link].SelectedItem as PortChoice;
            if(port==null||port.Name==""){Announce("请选择串口");return;}
            int other=1-link;
            if(engine.Inputs[other].Active && (string.Equals(port.Name,config.Ports[other].Name,StringComparison.OrdinalIgnoreCase) ||
                (port.Identity.Length>0 && string.Equals(port.Identity,config.Ports[other].Identity,StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(port.Name,engine.Live[other].Inspect(Clock.Now).Port,StringComparison.OrdinalIgnoreCase)))
            {Announce("两路请选择不同的串口");return;}
            var binding=config.Ports[link];
            binding.Name=port.Name;binding.Identity=port.Identity;
            binding.Baud=(int)(baudSelect[link].SelectedItem??57600);
            SaveConfig();
            reader.Start(binding.Clone());
        }

        void SaveConfig()
        {
            try {config.Save(prefsPath);}
            catch(IOException) {Announce("连接设置保存失败");}
            catch(UnauthorizedAccessException) {Announce("连接设置目录不可写");}
        }

        void ApplyRelay()
        {
            if(demo!=null){Announce("请先结束模拟");return;}
            int port;
            if(!int.TryParse(relayPort.Text,out port)||port<1||port>65535){Announce("UDP 端口应为 1 至 65535");return;}
            try
            {
                engine.Relay(relayChoices.SelectedIndex-1,port);
                config.Relay=relayChoices.SelectedIndex;config.RelayPort=port;SaveConfig();
                Announce(config.Relay==0?"已关闭转发":"已启用 "+Engine.Names[config.Relay-1]+" 本地转发");
            }
            catch(SocketException) {Announce("本地转发启动失败");}
        }

        void ToggleDemo()
        {
            if(engine.Inputs.Any(input=>input.Active)||engine.Recorder!=null){Announce("请先断开串口并停止录制");return;}
            if(demo==null)
            {
                engine.Relay(-1,config.RelayPort);
                foreach(var link in engine.Live) link.ClearHistory();
                demo=new DemoSource(engine);
                simulate.Content="结束模拟";
            }
            else
            {
                demo=null;
                for(int i=0;i<2;i++)
                {engine.Transition(i,"",false,"未连接",true);engine.Live[i].ClearHistory();}
                try{engine.Relay(config.Relay-1,config.RelayPort);}catch(SocketException){}
                simulate.Content="开启模拟";
            }
            Select(simulate,demo!=null);
        }

        async Task ToggleRecording()
        {
            if(busyRecord)return;
            busyRecord=true;
            try
            {
                if(engine.Recorder!=null)
                {
                    await engine.StopRecording();
                    if(engine.RecordingError==null)Announce("录制已保存");
                    if(currentPage==2)await RefreshFlights();
                }
                else if(demo!=null||engine.Live.Any(link=>link.Inspect(Clock.Now).Open))
                    engine.StartRecording(recordings,demo!=null);
            }
            catch(IOException) {Announce("无法创建录制文件");}
            catch(UnauthorizedAccessException) {Announce("录制目录不可写");}
            finally {busyRecord=false;}
        }

        async Task RefreshFlights()
        {
            int version=++flightRequest;
            FlightFile[] files;
            string active=engine.Recorder==null?null:engine.Recorder.PathName;
            try
            {
                files=await Task.Run(()=>Directory.Exists(recordings)
                    ? Directory.EnumerateFiles(recordings).Where(p=>p!=active&&FlightFile.IsRecording(p))
                        .Select(ReadFlight).Where(f=>f!=null).OrderByDescending(f=>f.Started).ToArray()
                    : new FlightFile[0]);
            }
            catch(IOException){Announce("读取飞行记录失败");return;}
            catch(UnauthorizedAccessException){Announce("飞行记录目录不可读");return;}
            if(version!=flightRequest||exiting)return;
            if(renamingFlight!=null){refreshAfterRename=true;return;}
            flightList.Children.Clear();
            if(files.Length==0){emptyFlights.Margin=new Thickness(5,10,0,0);flightList.Children.Add(emptyFlights);return;}
            foreach(var flight in files)
            {
                var item=new FlightListItem(flight,Duration(flight.Duration)+" · "+flight.Size+
                    (flight.Partial?" · 部分记录可回放":""),()=>OpenFlight(flight),BeginFlightRename);
                item.Editor.PreviewKeyDown+=(s,e)=>
                {
                    if(e.Key!=Key.Enter&&e.Key!=Key.Escape)return;
                    e.Handled=true;
                    EndFlightRename(e.Key==Key.Enter);
                    item.OpenButton.Focus();
                };
                item.Editor.LostFocus+=(s,e)=>{if(renamingFlight==item)EndFlightRename(true);};
                flightList.Children.Add(item);
            }
            UpdateFlightSelection();
        }

        void BeginFlightRename(FlightListItem item)
        {
            if(exiting||currentPage!=2||renamingFlight==item||!flightList.Children.Contains(item))return;
            EndFlightRename(true);
            renamingFlight=item;
            item.BeginEdit();
        }

        void EndFlightRename(bool save)
        {
            var item=renamingFlight;
            if(item==null)return;
            renamingFlight=null;
            string name=item.Editor.Text.Trim();
            if(save&&name.Length>0&&name!=item.DisplayName)
            {
                try {item.SaveName(name);}
                catch(IOException) {Announce("记录名称保存失败");}
                catch(UnauthorizedAccessException) {Announce("记录目录不可写");}
            }
            item.EndEdit();
            if(refreshAfterRename)
            {
                refreshAfterRename=false;
                if(!exiting){var ignored=RefreshFlights();}
            }
        }

        static FlightFile ReadFlight(string p)
        {
            try{return FlightFile.Inspect(p);}
            catch(InvalidDataException){return null;}
            catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(ArgumentOutOfRangeException){return null;}
        }

        void OpenFlight(FlightFile item)
        {
            if(seeking)return;
            if(replay!=null)replay.Dispose();
            selectedFlight=null;replay=null;playing=false;
            try {replay=new FlightReplay(item);replay.Seek(0);selectedFlight=item;}
            catch(Exception error)
            {
                if(!(error is IOException||error is InvalidDataException||error is UnauthorizedAccessException))throw;
                if(replay!=null)replay.Dispose();
                replay=null;UpdateFlightSelection();Announce("读取记录失败");return;
            }
            UpdateFlightSelection();
            playing=item.Duration>0;updatingScrub=false;
            lastTick=Clock.Now;
            scrub.Maximum=Math.Max(1,item.Duration);
            scrub.Value=0;
            UpdatePlaybackIcon();
        }

        void UpdateFlightSelection()
        {
            string selectedPath=selectedFlight==null?null:selectedFlight.PathName;
            foreach(var item in flightList.Children.OfType<FlightListItem>())
            {
                bool selected=string.Equals(item.Flight.PathName,selectedPath,StringComparison.OrdinalIgnoreCase);
                Select(item.OpenButton,selected);
                if(selected)item.BringIntoView();
            }
        }

        void TogglePlayback()
        {
            if(replay==null||seeking)return;
            if(replay.Position>=selectedFlight.Duration)
            {
                if(selectedFlight.Duration==0)return;
                Seek(0);
                playing=true;
            }
            else playing=!playing;
            lastTick=Clock.Now;
            UpdatePlaybackIcon();
        }

        void UpdatePlaybackIcon()
        {
            if(playbackIconPlaying==playing)return;
            playbackIconPlaying=playing;
            string action=playing?"暂停":"播放";
            playback.ToolTip=action;
            System.Windows.Automation.AutomationProperties.SetName(playback,action);
            FadeGlyph(playGlyph,playing?0:1);
            FadeGlyph(pauseGlyph,playing?1:0);
            Select(playback,playing);
        }

        void FadeGlyph(UIElement glyph,double opacity)
        {
            double from=glyph.Opacity;
            glyph.BeginAnimation(UIElement.OpacityProperty,null);
            glyph.Opacity=opacity;
            if(AnimationsEnabled)
                glyph.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(from,opacity,TimeSpan.FromMilliseconds(170))
                    {EasingFunction=new QuadraticEase {EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
        }

        Task Seek(long ms)
        {
            if(replay==null||seeking||scrubSync)return seekTask;
            seekTask=SeekFlight(replay,Math.Min(ms,selectedFlight.Duration));
            return seekTask;
        }

        async Task SeekFlight(FlightReplay player,long position)
        {
            seeking=true;
            try {await Task.Run(()=>player.Seek(position));}
            catch(Exception error)
            {
                if(!(error is IOException||error is InvalidDataException||error is UnauthorizedAccessException))throw;
                Announce("读取记录失败");playing=false;
            }
            finally {seeking=false;if(exiting)player.Dispose();}
        }

        async Task ImportFlight()
        {
            if(importing)return;
            var dialog=new OpenFileDialog {Filter="CSV (*.csv)|*.csv",CheckFileExists=true};
            if(dialog.ShowDialog(this)!=true)return;
            await ImportFlightFile(dialog.FileName);
        }

        async Task ImportFlightFile(string path)
        {
            importing=true;import.IsEnabled=false;
            try
            {
                var flight=await Task.Run(()=>CsvFlight.Import(path,recordings));
                if(exiting)return;
                await RefreshFlights();
                await seekTask;
                if(exiting)return;
                OpenFlight(flight);
                if(selectedFlight==flight)Announce("CSV 已导入");
            }
            catch(InvalidDataException error){Announce(error.Message);}
            catch(IOException){Announce("读写 CSV 失败");}
            catch(UnauthorizedAccessException){Announce("CSV 或记录目录无法访问");}
            finally {importing=false;import.IsEnabled=true;}
        }

        async Task ExportFlight()
        {
            var flight=selectedFlight;
            if(flight==null||exporting)return;
            var dialog=new SaveFileDialog {Filter="CSV (*.csv)|*.csv",FileName=System.IO.Path.GetFileNameWithoutExtension(flight.PathName)+".csv"};
            if(dialog.ShowDialog(this)!=true)return;
            exporting=true;export.IsEnabled=false;
            try {await Task.Run(()=>flight.Export(dialog.FileName));Announce("CSV 已导出");}
            catch(IOException){Announce("导出失败");}
            catch(UnauthorizedAccessException){Announce("导出目录不可写");}
            finally {exporting=false;export.IsEnabled=selectedFlight!=null;}
        }

        void Announce(string message)
        {
            Text(banner,message);bannerUntil=Clock.Now+3500;
            banner.Visibility=Visibility.Visible;
            ((Border)banner.Parent).Visibility=Visibility.Visible;
        }

        void Tick()
        {
            long now=Clock.Now;
            if(demo!=null)demo.Tick(now);
            var status=engine.Live.Select(link=>link.Inspect(now)).ToArray();
            for(int i=0;i<2;i++) UpdateLink(i,status[i],now);
            if(currentPage==0)UpdateAttitude(status[source],now);
            if(now>=nextCompare && currentPage==1)
            {
                nextCompare=now+250;
                long? difference=LinkData.ArrivalDifference(engine.Live[0],engine.Live[1],now);
                Text(arrival,difference.HasValue?(difference.Value>0?"+":"")+difference.Value+" ms":"—");
                arrival.ToolTip="LR24-F 到达时刻减去 X7 到达时刻";
            }

            int page=currentPage;
            long plotTime=page==1&&freeze?frozen:now;
            LinkData[] plotData=engine.Live;
            int lastPlot=2;
            if(page==2)
            {
                playback.IsEnabled=replay!=null&&!seeking&&selectedFlight.Duration>0;
                scrub.IsEnabled=replay!=null&&selectedFlight.Duration>0;
                export.IsEnabled=selectedFlight!=null&&!exporting;
                if(replay!=null&&!seeking)
                {
                    if(playing)
                    {
                        double speed=PlaybackRates[Math.Max(0,speeds.SelectedIndex)];
                        try{replay.Seek(Math.Min(selectedFlight.Duration,replay.Position+(long)(Math.Max(0,now-lastTick)*speed)));}
                        catch(Exception error)
                        {
                            if(!(error is IOException||error is InvalidDataException||error is UnauthorizedAccessException))throw;
                            playing=false;Announce("读取记录失败");
                        }
                        if(replay.Position>=selectedFlight.Duration)playing=false;
                    }
                    if(!updatingScrub)
                    {scrubSync=true;scrub.Value=replay.Position;scrubSync=false;}
                    Text(playbackText,Duration(updatingScrub?(long)scrub.Value:replay.Position)+" / "+Duration(selectedFlight.Duration));
                }
                else if(replay==null)Text(playbackText,"00:00 / 00:00");
                UpdatePlaybackIcon();
                plotTime=replay==null||seeking?0:replay.Position;
                plotData=replay==null||seeking?null:replay.Links;
                lastPlot=Array.FindLastIndex(playbackMetrics,meter=>meter!=HiddenMetric);
            }
            for(int i=0;i<=lastPlot;i++)
                if(page!=2||playbackMetrics[i]!=HiddenMetric)
                    charts[page][i].Draw(plotData,plotTime,ranges[page],page==1&&split,i==lastPlot,cursors[page]);
            lastTick=now;

            var recording=engine.Recorder;
            record.IsEnabled=!busyRecord&&(recording!=null||demo!=null||status.Any(link=>link.Open));
            record.Content=recording==null?"开始录制":recording.Active?"停止录制 · "+Duration(now-recording.Started):"结束录制";
            Select(record,recording!=null&&recording.Active);
            if(engine.RecordingError!=null&&engine.RecordingError!=sessionNotice)
            {sessionNotice=engine.RecordingError;Announce(sessionNotice);}
            else if(engine.RecordingError==null) sessionNotice=null;
            if(now>bannerUntil&&banner.Visibility==Visibility.Visible)
            {banner.Visibility=Visibility.Collapsed;((Border)banner.Parent).Visibility=Visibility.Collapsed;}
        }

        void UpdateLink(int i,LinkInfo state,long now)
        {
            string label=demo!=null?"模拟":state.State;
            Text(linkState[i],label);
            statusDots[i].Fill=demo!=null||state.State=="接收中"?Accent:Quiet;
            bool received=state.Open&&state.LastPacket>=0&&now-state.LastPacket<3200;
            bool validAtt=received&&state.Attitude>=0&&now-state.Attitude<1300;
            Text(linkNumbers[i,0],validAtt?Decimal(state.AttitudeRate)+" Hz":"—");
            Text(linkNumbers[i,1],received&&state.Attitude>=0?(now-state.Attitude)+" ms":"—");
            Text(linkNumbers[i,2],received?Decimal(state.BytesRate,"0.00")+" kB/s":"—");
            if(settingsCover.Visibility!=Visibility.Visible)return;
            var radio=engine.Live[i].Latest(Metric.Rssi);
            var signal=radio.HasValue&&state.Open&&now-radio.Value.At<3500?"   RSSI  "+Decimal(radio.Value.Value,"0"):"";
            var retryHint=state.State==SerialInput.AccessDenied?"\n关闭占用串口的程序，释放后会自动重试。"
                :state.State==SerialInput.PeerPortInUse?"\n请为两路分别选择串口。":"";
            Text(diagnostics[i],(state.Port.Length==0?"":state.Port+"  ·  ")+label+"\n"+
                Decimal(state.FrameRate,"0.0")+" 帧/s   校验异常 "+state.Bad+"   未识别 "+state.Unknown+signal+retryHint);
            bool active=engine.Inputs[i].Active;
            portAction[i].Content=active?"断开":"连接";
            Select(portAction[i],active);
            portAction[i].IsEnabled=demo==null;
            portSelect[i].IsEnabled=baudSelect[i].IsEnabled=!active&&demo==null;
        }

        void UpdateAttitude(LinkInfo info,long now)
        {
            var link=engine.Live[source];var values=new double?[3];
            for(int i=0;i<3;i++)
            {
                var point=link.Latest(Metric.Roll+i); values[i]=point.HasValue?(double?)point.Value.Value:null;
                Text(attitudeValues[i],values[i].HasValue?Decimal(values[i].Value)+"°":"—");
            }
            bool fresh=info.Open&&info.Attitude>=0&&now-info.Attitude<1300;
            horizon.Set(values[0],values[1],fresh);
            for(int i=0;i<3;i++)attitudeValues[i].Foreground=fresh?Ink:Muted;
            Text(attitudeState,info.Attitude>=0&&!fresh?"姿态已过期":"");
            Text(flightMode,info.Mode=="—"?"":info.Mode);
        }

        public void SavePreview(string path, string view)
        {
            const int width=1366,height=790;
            if (view == "links" || view == "rssi")
            {
                ShowPage(1);
                ApplyComparison(3);
                if (view == "rssi") metricsSelect[0].SelectedItem = Meter.All[(int)Metric.Rssi];
            }
            if (view == "flights") ShowPage(2);
            if (view == "settings") OpenSettings();
            demo.Tick(Clock.Now+32000);
            Tick();
            var moment=Clock.Now+32000;
            var states=engine.Live.Select(link=>link.Inspect(moment)).ToArray();
            for(int i=0;i<2;i++)UpdateLink(i,states[i],moment);
            UpdateAttitude(states[source],moment);
            if (currentPage != 2)
                for (int i = 0; i < 3; i++) charts[currentPage][i].Draw(engine.Live, moment, 30, false, i == 2, null);
            root.Measure(new Size(width,height));root.Arrange(new Rect(0,0,width,height));root.UpdateLayout();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(path))png.Save(file);
        }

        void Release()
        {
            exiting=true;timer.Stop();
            EndFlightRename(true);
            if(replay!=null&&!seeking)replay.Dispose();
            engine.Dispose();
        }
    }

    static class Positioning
    {
        public static T AtRight<T>(this T element) where T:FrameworkElement
        {element.HorizontalAlignment=HorizontalAlignment.Right;return element;}
    }
}
