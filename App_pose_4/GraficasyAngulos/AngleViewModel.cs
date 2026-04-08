using Microsoft.Maui.Graphics;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace App_pose_4
{
    public class AngleViewModel : INotifyPropertyChanged
    {
        private string _name;
        private string _valueText;
        private Color _color;
        private FontAttributes _fontAttributes;
        
        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(); }
        }

        public string ValueText
        {
            get => _valueText;
            set { _valueText = value; OnPropertyChanged(); }
        }

        public Color Color
        {
            get => _color;
            set { _color = value; OnPropertyChanged(); }
        }

        public FontAttributes FontAttributes
        {
            get => _fontAttributes;
            set { _fontAttributes = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void OnPropertyChanged([CallerMemberName] string propName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
    }
}