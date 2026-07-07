using Microsoft.Win32;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace VideoPlayer
{
    public partial class MainWindow : Window
    {
        DispatcherTimer timer;
        bool isDragging = false;
        bool isFullscreen = false;
        bool isPlaying = false;
        bool isMuted = false;
        double oldVolume = 0.5;
        
        private WindowState _previousState = WindowState.Normal;
        private List<string> playlist = new List<string>();
        private int currentIndex = 0;

        // DWM API for Dark Mode Title Bar
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        public MainWindow()
        {
            InitializeComponent();

            // Set Initial Theme and Title Bar color
            this.SourceInitialized += (s, e) => SetTheme(true);

            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(500);
            timer.Tick += Timer_Tick;
            timer.Start();

            // Allow dragging window via video area
            this.MouseDown += (s, e) => {
                if (e.LeftButton == MouseButtonState.Pressed && !isFullscreen) this.DragMove();
            };

        }

        // Update your Open_Click to handle the playlist
        private void Open_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog open = new OpenFileDialog();
            open.Filter = "Video Files|*.mp4;*.avi;*.wmv";
            open.Multiselect = true;

            if (open.ShowDialog() == true)
            {
                playlist = open.FileNames.ToList();
                currentIndex = 0;
                PlayVideoAtIndex(currentIndex);
            }
        }

        private void PlayVideoAtIndex(int index)
        {
            if (playlist.Count > 0 && index >= 0 && index < playlist.Count)
            {
                mediaPlayer.Source = new Uri(playlist[index]);
                mediaPlayer.Play();
                isPlaying = true;
                btnPlayPause.Content = "\uE769"; // Pause Icon
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (playlist.Count == 0) return;

            currentIndex++;
            if (currentIndex >= playlist.Count) currentIndex = 0; // Loop back to start

            PlayVideoAtIndex(currentIndex);
            Keyboard.ClearFocus();
        }

        private void Previous_Click(object sender, RoutedEventArgs e)
        {
            if (playlist.Count == 0) return;

            currentIndex--;
            if (currentIndex < 0) currentIndex = playlist.Count - 1; // Loop to end

            PlayVideoAtIndex(currentIndex);
            Keyboard.ClearFocus();
        }

        private void PlayPause_Click(object sender, RoutedEventArgs e)
        {
            TogglePlayback();
        }

        private void TogglePlayback()
        {
            if (mediaPlayer.Source == null) return;

            if (isPlaying)
            {
                mediaPlayer.Pause();
                // Use \u followed by the 4-digit hex code
                btnPlayPause.Content = "\uE768"; // Play Icon
                isPlaying = false;
            }
            else
            {
                mediaPlayer.Play();
                btnPlayPause.Content = "\uE769"; // Pause Icon
                isPlaying = true;
            }
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            mediaPlayer.Stop();
            btnPlayPause.Content = "\uE768"; // Play Icon
            isPlaying = false;
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (mediaPlayer.Source != null && mediaPlayer.NaturalDuration.HasTimeSpan && !isDragging)
            {
                progressBar.Maximum = mediaPlayer.NaturalDuration.TimeSpan.TotalSeconds;
                progressBar.Value = mediaPlayer.Position.TotalSeconds;
            }
        }

        private void ProgressBar_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (isDragging)
            {
                mediaPlayer.Position = TimeSpan.FromSeconds(progressBar.Value);
            }
        }

        private void progressBar_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            isDragging = true;

            // 1. Calculate the click position
            Point mousePos = e.GetPosition(progressBar);
            double ratio = mousePos.X / progressBar.ActualWidth;
            double newValue = ratio * progressBar.Maximum;

            // 2. Update the Slider UI immediately
            progressBar.Value = newValue;

            // 3. Optional: If you want the video to jump on the FIRST click 
            // but not lag while dragging, keep this line. 
            // If it still feels laggy, remove this line and only seek on MouseUp.
            mediaPlayer.Position = TimeSpan.FromSeconds(newValue);
        }

        private void progressBar_PreviewMouseUp(object sender, MouseButtonEventArgs e)
        {
            // 1. Set the final position when the user lets go
            if (mediaPlayer.Source != null)
            {
                mediaPlayer.Position = TimeSpan.FromSeconds(progressBar.Value);
            }

            // 2. Resume the timer logic
            isDragging = false;
        }

        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (mediaPlayer == null) return;

            mediaPlayer.Volume = volumeSlider.Value;

            // FIX: If the user moves the slider while muted, un-mute automatically
            if (isMuted && volumeSlider.Value > 0)
            {
                isMuted = false;
            }

            UpdateVolumeIcon(volumeSlider.Value);
        }

        private void UpdateVolumeIcon(double vol)
        {
            // FIX: Remove the "|| isMuted" check here so the icon 
            // strictly follows the actual volume value
            if (vol <= 0)
            {
                btnMute.Content = "\uE74F"; // Mute icon
            }
            else if (vol < 0.4)
            {
                btnMute.Content = "\uE993"; // Volume Low
            }
            else if (vol < 0.8)
            {
                btnMute.Content = "\uE994"; // Volume Mid
            }
            else
            {
                btnMute.Content = "\uE995"; // Volume High
            }
        }

        private void Mute_Click(object sender, RoutedEventArgs e)
        {
            if (!isMuted)
            {
                oldVolume = volumeSlider.Value;
                volumeSlider.Value = 0;
                isMuted = true;
            }
            else
            {
                volumeSlider.Value = oldVolume > 0 ? oldVolume : 0.5;
                isMuted = false;
            }
        }

        // FULLSCREEN
        private void Fullscreen_Click(object sender, RoutedEventArgs e)
        {
            if (!isFullscreen)
            {
                // 1. Save the current state BEFORE changing anything
                _previousState = this.WindowState;

                // 2. Set style to None
                this.WindowStyle = WindowStyle.None;

                // 3. Force a refresh if already maximized to hide the Taskbar
                if (this.WindowState == WindowState.Maximized)
                {
                    this.WindowState = WindowState.Normal;
                }

                this.WindowState = WindowState.Maximized;
                isFullscreen = true;

                // Hide menu in fullscreen
                mainMenu.Visibility = Visibility.Collapsed;
            }
            else
            {
                // 4. Restore the border style
                this.WindowStyle = WindowStyle.SingleBorderWindow;

                // 5. Restore the window to exactly what it was before
                this.WindowState = _previousState;

                isFullscreen = false;

                // Show menu when exiting fullscreen
                mainMenu.Visibility = Visibility.Visible;
            }
        }

        private void DarkMode_Click(object sender, RoutedEventArgs e) => SetTheme(true);
        private void LightMode_Click(object sender, RoutedEventArgs e) => SetTheme(false);

        private void SetTheme(bool isDark)
        {
            menuDark.IsChecked = isDark;
            menuLight.IsChecked = !isDark;

            if (isDark)
            {
                this.Resources["WindowBackground"] = new SolidColorBrush(Color.FromRgb(5, 5, 5));
                this.Resources["MenuBackground"] = new SolidColorBrush(Color.FromRgb(17, 17, 17));
                this.Resources["TextColor"] = Brushes.White;
                /**
                this.Resources["SubMenuBackground"] = new SolidColorBrush(Color.FromRgb(34, 34, 34));
                this.Resources["SliderBackground"] = new SolidColorBrush(Color.FromArgb(51, 255, 255, 255));
                this.Resources["SliderThumbFill"] = Brushes.White;
                */
                this.Resources["MenuHoverBackground"] = new SolidColorBrush(Color.FromRgb(26, 26, 26));
            }
            else
            {
                this.Resources["WindowBackground"] = Brushes.WhiteSmoke;
                this.Resources["MenuBackground"] = Brushes.LightGray;
                this.Resources["TextColor"] = Brushes.Black;
                /**
                this.Resources["SubMenuBackground"] = Brushes.Gainsboro;
                this.Resources["SliderBackground"] = new SolidColorBrush(Color.FromArgb(51, 0, 0, 0));
                this.Resources["SliderThumbFill"] = Brushes.Black;
                */
                this.Resources["MenuHoverBackground"] = Brushes.Silver;
            }

            // Apply Immersive Dark Mode to system title bar
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int attributeValue = isDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref attributeValue, sizeof(int));
            }
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);

            switch (e.Key)
            {
                // Seeking (Jump 5 seconds)
                case Key.Left:
                    mediaPlayer.Position -= TimeSpan.FromSeconds(5);
                    e.Handled = true; // Tell the system we've handled it, don't move sliders
                    break;

                case Key.Right:
                    mediaPlayer.Position += TimeSpan.FromSeconds(5);
                    e.Handled = true;
                    break;
                // Playback Control
                case Key.Space:
                    TogglePlayback();
                    break;

                // Fullscreen Toggles
                case Key.F:
                case Key.F11:
                    Fullscreen_Click(null, null); // Added null arguments to match your method signature
                    break;

                case Key.Escape:
                    if (isFullscreen) Fullscreen_Click(null, null);
                    break;

                // Volume Controls
                case Key.Up:
                    volumeSlider.Value = Math.Min(1, volumeSlider.Value + 0.05);
                    break;

                case Key.Down:
                    volumeSlider.Value = Math.Max(0, volumeSlider.Value - 0.05);
                    break;

                // Mute
                case Key.M:
                    Mute_Click(null, null);
                    break;

                // Stop
                case Key.S:
                    Stop_Click(null, null);
                    break;

                // Press 'N' for Next
                case Key.N:
                    Next_Click(null, null);
                    break;

                // Press 'P' for Previous
                case Key.P: 
                    Previous_Click(null, null);
                    break;

                case Key.MediaNextTrack:
                    Next_Click(null, null);
                    break;

                case Key.MediaPreviousTrack:
                    Previous_Click(null, null);
                    break;
            }
        }
    }
}