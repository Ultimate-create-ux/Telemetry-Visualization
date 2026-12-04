using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Telemetry
{
    sealed class FlightListItem : Grid
    {
        readonly TextBlock caption;
        public readonly FlightFile Flight;
        public readonly Button OpenButton;
        public readonly TextBox Editor;
        public string DisplayName { get; private set; }

        readonly string details;

        public FlightListItem(FlightFile flight,string details,Action open,Action<FlightListItem> rename)
        {
            Flight=flight;
            this.details=details;
            Margin=new Thickness(3);
            OpenButton=new Button {Margin=new Thickness(0)};
            OpenButton.Click+=(s,e)=>open();
            Children.Add(OpenButton);

            var text=new Grid {Margin=new Thickness(13,0,13,0)};
            caption=new TextBlock {FontSize=15,VerticalAlignment=VerticalAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,IsHitTestVisible=false,
                Foreground=(Brush)Application.Current.FindResource("Ink")};
            text.Children.Add(caption);
            Editor=new TextBox {Style=(Style)Application.Current.FindResource("FlightNameEditor"),
                Visibility=Visibility.Collapsed};
            AutomationProperties.SetName(Editor,"记录名称");
            text.Children.Add(Editor);
            Children.Add(text);

            var renameItem=new MenuItem {Header="重命名",InputGestureText="F2",
                Style=(Style)Application.Current.FindResource("FlightNameMenuItem")};
            renameItem.Click+=(s,e)=>Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>rename(this)));
            OpenButton.ContextMenu=new ContextMenu {FontFamily=InterfaceFont.Family,
                Style=(Style)Application.Current.FindResource("FlightNameMenu")};
            OpenButton.ContextMenu.Items.Add(renameItem);
            SetDisplayName(ReadName());
        }

        void SetDisplayName(string name)
        {
            DisplayName=name;
            caption.Text=name+"  ·  "+Flight.Kind;
            AutomationProperties.SetName(OpenButton,caption.Text);
            OpenButton.ToolTip=name+" · "+details;
        }

        string NamePath { get {return Flight.PathName+".name";} }

        string ReadName()
        {
            try
            {
                var name=File.ReadAllText(NamePath).Trim();
                if(name.Length>0)return name;
            }
            catch(IOException){}
            catch(UnauthorizedAccessException){}
            return Flight.Label;
        }

        public void SaveName(string name)
        {
            string temporary=NamePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temporary,name);
                if(File.Exists(NamePath))File.Replace(temporary,NamePath,null);
                else File.Move(temporary,NamePath);
                SetDisplayName(name);
            }
            finally {if(File.Exists(temporary))File.Delete(temporary);}
        }

        public void BeginEdit()
        {
            Editor.Text=DisplayName;
            OpenButton.Opacity=0;
            caption.Visibility=Visibility.Hidden;
            Editor.Visibility=Visibility.Visible;
            Editor.Focus();
            Editor.SelectAll();
        }

        public void EndEdit()
        {
            Editor.Visibility=Visibility.Collapsed;
            caption.Visibility=Visibility.Visible;
            OpenButton.Opacity=1;
        }
    }
}
