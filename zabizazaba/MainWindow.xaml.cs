using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace NetworkAnalyzer
{
    public partial class MainWindow : Window
    {
        // Модель данных для сетевого интерфейса (упрощённая)
        public class NetworkInterfaceInfo
        {
            public string Name { get; set; }
            public string DisplayName => $"{Name} ({IPAddress ?? "—"})";
            public string IPAddress { get; set; }
            public string SubnetMask { get; set; }
            public string MACAddress { get; set; }
            public string Status { get; set; }
            public string Speed { get; set; }
            public string InterfaceType { get; set; }
            public string Description { get; set; }
        }

        private ObservableCollection<NetworkInterfaceInfo> _interfaces;
        private List<string> _urlHistory = new List<string>();

        public MainWindow()
        {
            InitializeComponent();
            LoadNetworkInterfaces();
        }

        // Загрузка всех сетевых интерфейсов
        private void LoadNetworkInterfaces()
        {
            _interfaces = new ObservableCollection<NetworkInterfaceInfo>();
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                // Пропускаем интерфейсы без IPv4 адреса (для краткости)
                var ipProps = ni.GetIPProperties();
                var ipv4Address = ipProps.UnicastAddresses
                    .FirstOrDefault(addr => addr.Address.AddressFamily == AddressFamily.InterNetwork);
                if (ipv4Address == null)
                    continue;

                var info = new NetworkInterfaceInfo
                {
                    Name = ni.Name,
                    IPAddress = ipv4Address.Address.ToString(),
                    SubnetMask = ipv4Address.IPv4Mask?.ToString() ?? "—",
                    MACAddress = BitConverter.ToString(ni.GetPhysicalAddress().GetAddressBytes()),
                    Status = ni.OperationalStatus.ToString(),
                    Speed = ni.Speed > 0 ? (ni.Speed / 1_000_000) + " Mbps" : "—",
                    InterfaceType = ni.NetworkInterfaceType.ToString(),
                    Description = ni.Description
                };
                _interfaces.Add(info);
            }

            InterfacesListBox.ItemsSource = _interfaces;
        }

        // Отображение деталей выбранного интерфейса
        private void InterfacesListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (InterfacesListBox.SelectedItem is NetworkInterfaceInfo selected)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"Имя: {selected.Name}");
                sb.AppendLine($"Описание: {selected.Description}");
                sb.AppendLine($"IP-адрес: {selected.IPAddress}");
                sb.AppendLine($"Маска подсети: {selected.SubnetMask}");
                sb.AppendLine($"MAC-адрес: {selected.MACAddress}");
                sb.AppendLine($"Состояние: {selected.Status}");
                sb.AppendLine($"Скорость: {selected.Speed}");
                sb.AppendLine($"Тип интерфейса: {selected.InterfaceType}");
                InterfaceDetails.Text = sb.ToString();
            }
            else
            {
                InterfaceDetails.Text = string.Empty;
            }
        }

        // Разбор URL и отображение компонентов
        private void ParseButton_Click(object sender, RoutedEventArgs e)
        {
            string url = UrlTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                MessageBox.Show("Введите URL");
                return;
            }

            try
            {
                // Пытаемся создать корректный Uri (добавляем схему по умолчанию, если её нет)
                if (!url.Contains("://"))
                    url = "http://" + url;

                var uri = new Uri(url);
                DisplayUrlComponents(uri);

                // Добавляем в историю, если ещё нет
                if (!_urlHistory.Contains(uri.OriginalString))
                {
                    _urlHistory.Add(uri.OriginalString);
                    HistoryListBox.ItemsSource = null;
                    HistoryListBox.ItemsSource = _urlHistory;
                }
            }
            catch (UriFormatException)
            {
                MessageBox.Show("Некорректный формат URL");
            }
        }

        // Отображение компонентов URI
        private void DisplayUrlComponents(Uri uri)
        {
            UrlComponentsPanel.Children.Clear();
            AddComponent("Схема (протокол):", uri.Scheme);
            AddComponent("Хост:", uri.Host);
            AddComponent("Порт:", uri.Port.ToString());
            AddComponent("Путь:", uri.AbsolutePath);
            AddComponent("Параметры запроса:", uri.Query);
            AddComponent("Фрагмент:", uri.Fragment);
        }

        private void AddComponent(string label, string value)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.Bold, Width = 150 });
            panel.Children.Add(new TextBlock { Text = string.IsNullOrEmpty(value) ? "—" : value });
            UrlComponentsPanel.Children.Add(panel);
        }

        // Ping выбранного хоста
        private void PingButton_Click(object sender, RoutedEventArgs e)
        {
            string host = ExtractHostFromUrl();
            if (string.IsNullOrEmpty(host))
                return;

            try
            {
                using (var ping = new Ping())
                {
                    var reply = ping.Send(host);
                    if (reply.Status == IPStatus.Success)
                        MessageBox.Show($"Ping успешен: {reply.RoundtripTime} мс", "Результат");
                    else
                        MessageBox.Show($"Ping не удался: {reply.Status}", "Результат");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка ping: {ex.Message}");
            }
        }

        // Получение DNS-информации
        private void DnsButton_Click(object sender, RoutedEventArgs e)
        {
            string host = ExtractHostFromUrl();
            if (string.IsNullOrEmpty(host))
                return;

            try
            {
                var entry = Dns.GetHostEntry(host);
                var sb = new StringBuilder();
                sb.AppendLine($"Каноническое имя: {entry.HostName}");
                sb.AppendLine("IP-адреса:");
                foreach (var ip in entry.AddressList)
                {
                    string type = DetermineAddressType(ip);
                    sb.AppendLine($"  {ip} ({type})");
                }
                MessageBox.Show(sb.ToString(), "DNS информация");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка получения DNS: {ex.Message}");
            }
        }

        // Извлечение хоста из поля URL
        private string ExtractHostFromUrl()
        {
            string url = UrlTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(url))
            {
                MessageBox.Show("Введите URL");
                return null;
            }

            try
            {
                if (!url.Contains("://"))
                    url = "http://" + url;
                var uri = new Uri(url);
                return uri.Host;
            }
            catch
            {
                MessageBox.Show("Некорректный URL");
                return null;
            }
        }

        // Определение типа IP-адреса
        private string DetermineAddressType(IPAddress ip)
        {
            if (IPAddress.IsLoopback(ip))
                return "loopback";
            if (IsPrivateIp(ip))
                return "локальный";
            return "публичный";
        }

        private bool IsPrivateIp(IPAddress ip)
        {
            byte[] bytes = ip.GetAddressBytes();
            return bytes[0] == 10 ||
                   (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                   (bytes[0] == 192 && bytes[1] == 168);
        }

        // Двойной клик по истории — вставить URL в поле и разобрать
        private void HistoryListBox_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (HistoryListBox.SelectedItem is string url)
            {
                UrlTextBox.Text = url;
                ParseButton_Click(sender, null);
            }
        }

        // Очистка истории
        private void ClearHistory_Click(object sender, RoutedEventArgs e)
        {
            _urlHistory.Clear();
            HistoryListBox.ItemsSource = null;
        }
    }
}