using App_pose_4.Models;
using Microsoft.Maui.Controls;

namespace App_pose_4.Controls
{
    public partial class SessionIndicatorView : ContentView
    {
        public static readonly BindableProperty SessionProperty =
            BindableProperty.Create(nameof(Session), typeof(AnalysisSession), typeof(SessionIndicatorView));

        public AnalysisSession Session
        {
            get => (AnalysisSession)GetValue(SessionProperty);
            set => SetValue(SessionProperty, value);
        }

        public SessionIndicatorView()
        {
            InitializeComponent();
        }
    }
}