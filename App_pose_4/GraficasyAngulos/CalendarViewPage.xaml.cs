using Microsoft.Maui.Controls;
using App_pose_4;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization; // Namespace añadido
using System.Linq;

namespace App_pose_4
{
    public partial class CalendarViewPage : ContentPage
    {
        private DateTime _currentMonth;
        private DateTime? _selectedDate;
        private List<AnalysisSession> _allSessions = new();

        public DateTime? SelectedDate
        {
            get => _selectedDate;
            set
            {
                _selectedDate = value;
                OnPropertyChanged();
                LoadDaySessions();
            }
        }

        public CalendarViewPage()
        {
            InitializeComponent();
            BindingContext = this;
            _currentMonth = DateTime.Today;
            LoadSessions();
            GenerateCalendar();
        }

        private void LoadSessions()
        {
            _allSessions = AppData.AllSessions;
        }

        private void GenerateCalendar()
        {
            // Actualizar encabezado
            monthLabel.Text = _currentMonth.ToString("MMMM yyyy", CultureInfo.CurrentCulture);

            // Limpiar calendario existente (excepto encabezados)
            for (int row = 1; row < 7; row++)
            {
                for (int col = 0; col < 7; col++)
                {
                    if (calendarGrid.Children.FirstOrDefault(c =>
                        Microsoft.Maui.Controls.Grid.GetRow((BindableObject)c) == row &&
                        Microsoft.Maui.Controls.Grid.GetColumn((BindableObject)c) == col) is View existingView)
                    {
                        calendarGrid.Children.Remove(existingView);
                    }
                }
            }

            // Calcular primer día del mes y primer día a mostrar
            var firstDayOfMonth = new DateTime(_currentMonth.Year, _currentMonth.Month, 1);
            var startDate = firstDayOfMonth.AddDays(-(int)firstDayOfMonth.DayOfWeek);

            // Generar días del calendario
            int rowIndex = 1;
            int colIndex = 0;

            for (int i = 0; i < 42; i++) // 6 semanas
            {
                var currentDate = startDate.AddDays(i);

                var dayButton = new CalendarDayButton
                {
                    Date = currentDate,
                    IsCurrentMonth = currentDate.Month == _currentMonth.Month,
                    SessionCount = _allSessions.Count(s => s.CreatedAt.Date == currentDate.Date)
                };

                dayButton.Clicked += OnDayButtonClicked;

                if (SelectedDate.HasValue && currentDate.Date == SelectedDate.Value.Date)
                {
                    dayButton.IsSelected = true;
                }

                calendarGrid.Children.Add(dayButton);
                Grid.SetRow(dayButton, rowIndex);
                Grid.SetColumn(dayButton, colIndex);

                colIndex++;
                if (colIndex > 6)
                {
                    colIndex = 0;
                    rowIndex++;
                }
            }
        }

        private void OnDayButtonClicked(object sender, EventArgs e)
        {
            // Deseleccionar todos los botones
            foreach (var child in calendarGrid.Children)
            {
                if (child is CalendarDayButton dayButton)
                {
                    dayButton.IsSelected = false;
                }
            }

            // Seleccionar el botón actual
            if (sender is CalendarDayButton selectedButton)
            {
                selectedButton.IsSelected = true;
                SelectedDate = selectedButton.Date;
            }
        }

        private void LoadDaySessions()
        {
            if (!SelectedDate.HasValue) return;

            var sessions = _allSessions
                .Where(s => s.CreatedAt.Date == SelectedDate.Value.Date)
                .OrderBy(s => s.CreatedAt)
                .ToList();

            daySessionsCollection.ItemsSource = sessions;
        }

        private void OnPreviousMonthClicked(object sender, EventArgs e)
        {
            _currentMonth = _currentMonth.AddMonths(-1);
            SelectedDate = null;
            GenerateCalendar();
        }

        private void OnNextMonthClicked(object sender, EventArgs e)
        {
            _currentMonth = _currentMonth.AddMonths(1);
            SelectedDate = null;
            GenerateCalendar();
        }

        private async void OnDaySessionSelected(object sender, SelectionChangedEventArgs e)
        {
            if (e.CurrentSelection.FirstOrDefault() is AnalysisSession selected)
            {
                var fullSession = AppData.LoadFullSession(selected.Id);
                if (fullSession != null)
                {
                    await Navigation.PushAsync(new SessionDetailPage(fullSession));
                }
            }
        }
    }

    public class CalendarDayButton : Frame
    {
        public DateTime Date { get; set; }
        public bool IsCurrentMonth { get; set; }
        public int SessionCount { get; set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                _isSelected = value;
                UpdateAppearance();
            }
        }

        private readonly Label _dayLabel;
        private readonly Label _sessionLabel;

        public CalendarDayButton()
        {
            Padding = new Thickness(5);
            CornerRadius = 20;
            HeightRequest = 50;
            WidthRequest = 50;
            HorizontalOptions = LayoutOptions.Center;
            VerticalOptions = LayoutOptions.Center;

            var grid = new Grid
            {
                RowDefinitions =
                    {
                    new RowDefinition { Height = new GridLength(1, GridUnitType.Star) },
                    new RowDefinition { Height = GridLength.Auto }
                    }
            };

            _dayLabel = new Label
            {
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center,
                FontSize = 16
            };

            _sessionLabel = new Label
            {
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.End,
                FontSize = 10
            };

            grid.Children.Add(_dayLabel);
            grid.Children.Add(_sessionLabel);
            Grid.SetRow(_sessionLabel, 1);

            Content = grid;

            var tapGesture = new TapGestureRecognizer();
            tapGesture.Tapped += (s, e) => Clicked?.Invoke(this, EventArgs.Empty);
            GestureRecognizers.Add(tapGesture);

            UpdateAppearance();
        }

        private void UpdateAppearance()
        {
            _dayLabel.Text = Date.Day.ToString();

            if (SessionCount > 0)
            {
                _sessionLabel.Text = $"{SessionCount} sesión(es)";
                _sessionLabel.IsVisible = true;
            }
            else
            {
                _sessionLabel.IsVisible = false;
            }

            if (!IsCurrentMonth)
            {
                BackgroundColor = Colors.LightGray;
                _dayLabel.TextColor = Colors.Gray;
            }
            else if (IsSelected)
            {
                BackgroundColor = Color.FromArgb("#FF4081");
                _dayLabel.TextColor = Colors.White;
                _sessionLabel.TextColor = Colors.White;
            }
            else
            {
                BackgroundColor = Colors.Transparent;
                _dayLabel.TextColor = Colors.Black;
                _sessionLabel.TextColor = Colors.Black;
            }
        }

        public event EventHandler Clicked;
    }

    public class NotNullToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value != null;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            // No necesitamos conversión inversa en este caso
            return null;
        }
    }
}