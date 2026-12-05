using System.Windows;
using CurrencyConverter.Services;
using CurrencyConverter.ViewModels;

namespace CurrencyConverter;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel(new CurrencyService()); // Создаёт главный «мозг» окна (ViewModel) и передаёт ему настоящий сетевой сервис для запросов к серверу (внедрение зависимостей)
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.InitializeAsync(); //как только окно появилось на экране, асинхронно запускает загрузку сохранённых настроек и курсов валют
    }
}
