using Microsoft.Maui.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;

namespace App_pose_4
{
    public partial class SessionHistoryPage : ContentPage
    {
        
        public ObservableCollection<Grouping<string, AnalysisSession>> SessionsGrouped { get; } = new();

        // Declarar _allSessions a nivel de clase (FIX)
        private List<AnalysisSession> _allSessions = new List<AnalysisSession>();

        public SessionHistoryPage()
        {
            InitializeComponent();
            BindingContext = this;
            LoadSessions();
        }

        private void LoadSessions()
        {
            // Usar la variable de nivel de clase (FIX)
            _allSessions = AppData.AllSessions
                .OrderByDescending(s => s.CreatedAt)
                .ToList();

            UpdateGroupedSessions(_allSessions);
        }

        private void UpdateGroupedSessions(List<AnalysisSession> sessions)
        {
            SessionsGrouped.Clear();

            var grouped = sessions
                .GroupBy(s => s.CreatedAt.ToString("MMMM yyyy"))
                .Select(g => new Grouping<string, AnalysisSession>(g.Key, g));

            foreach (var group in grouped)
            {
                SessionsGrouped.Add(group);
            }
        }

        // Manejador de búsqueda (FIX: usa la variable de clase)
        private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        {
            string searchText = e.NewTextValue?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(searchText))
            {
                UpdateGroupedSessions(_allSessions);
            }
            else
            {
                var filtered = _allSessions
                    .Where(s =>
                        (s.CustomName?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        s.CreatedAt.ToString("dd/MM/yyyy HH:mm").Contains(searchText) ||
                        (s.Configuration?.Name?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false)
                    )
                    .ToList();

                UpdateGroupedSessions(filtered);
            }
        }

        private async void OnSessionSelected(object sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (e.CurrentSelection.FirstOrDefault() is AnalysisSession selected)
                {
                    // Cargar la sesión completa en segundo plano
                    var fullSession = await Task.Run(() => AppData.LoadFullSession(selected.Id));

                    if (fullSession != null)
                    {
                        await Navigation.PushAsync(new SessionDetailPage(fullSession));
                    }
                    else
                    {
                        await DisplayAlert("Error", "No se pudo cargar la sesión", "OK");
                    }
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Error", $"Error al cargar sesión: {ex.Message}", "OK");
            }
            finally
            {
                ((CollectionView)sender).SelectedItem = null;
            }
        }

        private async void OnCalendarViewClicked(object sender, EventArgs e)
        {
            await Navigation.PushAsync(new CalendarViewPage());
        }
    }

    public class Grouping<K, T> : ObservableCollection<T>
    {
        public K Key { get; }

        public Grouping(K key, IEnumerable<T> items)
        {
            Key = key;
            foreach (var item in items)
            {
                Add(item);
            }
        }
    }
}