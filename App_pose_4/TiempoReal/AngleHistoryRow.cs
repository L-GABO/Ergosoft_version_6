using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;

namespace App_pose_4
{
    public class AngleHistoryRow : INotifyPropertyChanged
    {
        private string _codoDerecho = "-";
        private string _codoIzquierdo = "-";
        private string _rodillaDerecha = "-";
        private string _rodillaIzquierda = "-";
        private string _inclinacionEspalda = "-";
        public string CodoDerecho
        {
            get => _codoDerecho;
            set { _codoDerecho = value; OnPropertyChanged(); OnPropertyChanged(nameof(ColorCodoDerecho)); }
        }

        public string CodoIzquierdo
        {
            get => _codoIzquierdo;
            set { _codoIzquierdo = value; OnPropertyChanged(); OnPropertyChanged(nameof(ColorCodoIzquierdo)); }
        }

        public string RodillaDerecha
        {
            get => _rodillaDerecha;
            set { _rodillaDerecha = value; OnPropertyChanged(); OnPropertyChanged(nameof(ColorRodillaDerecha)); }
        }

        public string RodillaIzquierda
        {
            get => _rodillaIzquierda;
            set { _rodillaIzquierda = value; OnPropertyChanged(); OnPropertyChanged(nameof(ColorRodillaIzquierda)); }
        }

        public string InclinacionEspalda
        {
            get => _inclinacionEspalda;
            set { _inclinacionEspalda = value; OnPropertyChanged(); OnPropertyChanged(nameof(ColorInclinacionEspalda)); }
        }

        public Color ColorCodoDerecho => GetColor(CodoDerecho, 70, 100);
        public Color ColorCodoIzquierdo => GetColor(CodoIzquierdo, 70, 100);
        public Color ColorRodillaDerecha => GetColor(RodillaDerecha, 150, 180);
        public Color ColorRodillaIzquierda => GetColor(RodillaIzquierda, 150, 180);
        public Color ColorInclinacionEspalda => GetColor(InclinacionEspalda, 140, 170);

        private Color GetColor(string value, int min, int max)
        {
            if (int.TryParse(value, out int angle))
            {
                if (angle >= min && angle <= max)
                    return Colors.Green;
                else if ((angle >= min - 10 && angle < min) || (angle > max && angle <= max + 10))
                    return Colors.Orange;
                else
                    return Colors.Red;
            }
            return Colors.Gray;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void OnPropertyChanged([CallerMemberName] string propName = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
    }
}
