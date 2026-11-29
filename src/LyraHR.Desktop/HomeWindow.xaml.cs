using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace LyraHR;

public partial class HomeWindow : Window
{
    private readonly Database _database;
    private readonly MainWindow _adminWindow;
    private readonly DispatcherTimer _clockTimer;
    private DateTime _lastRegistrationUtc = DateTime.MinValue;

    public HomeWindow(Database database, MainWindow adminWindow)
    {
        _database = database;
        _adminWindow = adminWindow;
        InitializeComponent();

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();

        RefreshSettings();
        UpdateClock();
        Closing += HomeWindow_Closing;
    }

    public void RefreshSettings()
    {
        PublicAttendancePanel.Visibility =
            string.Equals(_database.GetSetting("public_attendance_enabled"), "true", StringComparison.OrdinalIgnoreCase)
                ? Visibility.Visible
                : Visibility.Collapsed;

        var logoPath = _database.GetSetting("brand_logo_path");
        if (!string.IsNullOrWhiteSpace(logoPath) && File.Exists(logoPath))
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(Path.GetFullPath(logoPath));
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                BrandLogoImage.Source = image;
                BrandLogoImage.Visibility = Visibility.Visible;
                BrandPlaceholder.Visibility = Visibility.Collapsed;
            }
            catch
            {
                BrandLogoImage.Source = null;
                BrandLogoImage.Visibility = Visibility.Collapsed;
                BrandPlaceholder.Visibility = Visibility.Visible;
            }
        }
        else
        {
            BrandLogoImage.Source = null;
            BrandLogoImage.Visibility = Visibility.Collapsed;
            BrandPlaceholder.Visibility = Visibility.Visible;
        }
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        ClockText.Text = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        var calendar = new PersianCalendar();
        DateText.Text = calendar.GetDayOfMonth(now).ToString("00") + "/" +
                        calendar.GetMonth(now).ToString("00") + "/" +
                        calendar.GetYear(now).ToString();
    }

    private void OpenAdmin_Click(object sender, RoutedEventArgs e)
    {
        var login = new AdminLoginWindow(_database) { Owner = this };
        if (login.ShowDialog() != true) return;
        Hide();
        _adminWindow.ShowAdminPanel();
    }

    private void RegisterByNumber_Click(object sender, RoutedEventArgs e)
    {
        if (!string.Equals(_database.GetSetting("public_attendance_enabled"), "true", StringComparison.OrdinalIgnoreCase))
        {
            PublicAttendancePanel.Visibility = Visibility.Collapsed;
            return;
        }

        var nowUtc = DateTime.UtcNow;
        if (nowUtc - _lastRegistrationUtc < TimeSpan.FromSeconds(3)) return;

        var employeeNumber = EmployeeNumberBox.Text.Trim();
        if (employeeNumber.Length == 0)
        {
            ShowAttendanceFeedback("شماره پرسنلی را وارد کنید.", false);
            EmployeeNumberBox.Focus();
            return;
        }

        var employee = _database.GetByEmployeeNumber(employeeNumber);
        if (employee is null)
        {
            ShowAttendanceFeedback("شماره پرسنلی پیدا نشد یا کارمند فعال نیست.", false);
            EmployeeNumberBox.SelectAll();
            EmployeeNumberBox.Focus();
            return;
        }

        var lastEvent = _database.LastEventType(employee.Id);
        var eventType = lastEvent == "ورود" ? "خروج" : "ورود";
        try
        {
            _database.AddAttendance(employee, 0, eventType, "شماره پرسنلی", "ثبت از صفحه عمومی نُوا");
            _lastRegistrationUtc = nowUtc;
            ShowAttendanceFeedback(employee.FullName + " — " + eventType + " با موفقیت ثبت شد | " + DateTime.Now.ToString("HH:mm:ss"), true);
            EmployeeNumberBox.Clear();
            EmployeeNumberBox.Focus();
        }
        catch (Exception ex)
        {
            ShowAttendanceFeedback("ثبت تردد انجام نشد: " + ex.Message, false);
        }
    }

    private void ShowAttendanceFeedback(string message, bool success)
    {
        AttendanceFeedbackText.Text = message;
        AttendanceFeedbackText.Foreground = success
            ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(5, 150, 105))
            : new SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28));
    }

    public void ShowPublicScreen()
    {
        RefreshSettings();
        if (!IsVisible) Show();
        WindowState = WindowState.Normal;
        ShowInTaskbar = true;
        Activate();
    }

    private void HomeWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
        ShowInTaskbar = false;
    }
}
