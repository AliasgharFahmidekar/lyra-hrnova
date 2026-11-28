using System.Windows;
using System.Windows.Controls;

namespace LyraHR;

public partial class EmployeeDialog : Window
{
    public Employee? Result { get; private set; }
    public EmployeeDialog(Employee? employee = null)
    {
        InitializeComponent();
        StatusBox.SelectedIndex = 0;
        if (employee is null) return;
        NumberBox.Text=employee.EmployeeNumber; FirstBox.Text=employee.FirstName; LastBox.Text=employee.LastName;
        DepartmentBox.Text=employee.Department; JobBox.Text=employee.JobTitle; MobileBox.Text=employee.Mobile;
        EmailBox.Text=employee.Email; StatusBox.SelectedIndex=employee.Status=="فعال"?0:1;
        FingerprintBox.Text=employee.FingerprintId?.ToString()??"";
        Result = new Employee { Id=employee.Id, CreatedAt=employee.CreatedAt };
    }
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if(string.IsNullOrWhiteSpace(NumberBox.Text)||string.IsNullOrWhiteSpace(FirstBox.Text)||string.IsNullOrWhiteSpace(LastBox.Text))
        { MessageBox.Show("شماره پرسنلی، نام و نام خانوادگی الزامی است.","اعتبارسنجی",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
        int? fp=null;
        if(!string.IsNullOrWhiteSpace(FingerprintBox.Text))
        {
            if(!int.TryParse(FingerprintBox.Text,out var parsed)||parsed<0||parsed>65535)
            { MessageBox.Show("شناسه اثر انگشت باید عددی بین ۰ تا ۶۵۵۳۵ باشد."); return; }
            fp=parsed;
        }
        Result ??= new Employee();
        Result.EmployeeNumber=NumberBox.Text.Trim(); Result.FirstName=FirstBox.Text.Trim(); Result.LastName=LastBox.Text.Trim();
        Result.Department=DepartmentBox.Text.Trim(); Result.JobTitle=JobBox.Text.Trim(); Result.Mobile=MobileBox.Text.Trim();
        Result.Email=EmailBox.Text.Trim(); Result.Status=(StatusBox.SelectedItem as ComboBoxItem)?.Content?.ToString()??"فعال";
        Result.FingerprintId=fp;
        DialogResult=true;
    }
}