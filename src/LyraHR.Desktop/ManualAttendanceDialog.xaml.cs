using System.Windows;
using System.Windows.Controls;
namespace LyraHR;
public partial class ManualAttendanceDialog : Window
{
    public Employee? SelectedEmployee => EmployeeBox.SelectedItem as Employee;
    public string EventType => (TypeBox.SelectedItem as ComboBoxItem)?.Content?.ToString()??"ورود";
    public string Note => NoteBox.Text.Trim();
    public ManualAttendanceDialog(List<Employee> employees)
    {
        InitializeComponent(); EmployeeBox.ItemsSource=employees; if(employees.Count>0) EmployeeBox.SelectedIndex=0; TypeBox.SelectedIndex=0;
    }
    private void Save_Click(object sender,RoutedEventArgs e)
    {
        if(SelectedEmployee is null){System.Windows.MessageBox.Show("کارمند را انتخاب کنید.");return;}
        if(string.IsNullOrWhiteSpace(Note)){System.Windows.MessageBox.Show("ثبت دستی باید دلیل داشته باشد.");return;}
        DialogResult=true;
    }
}