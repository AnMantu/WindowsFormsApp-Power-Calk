using OfficeOpenXml; // Требуется пакет EPPlus
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace NetworkAnalyzerCS
{
    public partial class MainForm : Form
    {
        private DataTable dtOverloads = new DataTable();
        private DataTable dtVoltage = new DataTable();

        // Константы сети
        private const double V_NOMINAL = 0.38; // кВ
        private const int I_NOMINAL_DEFAULT = 144; // А для 100 кВА

        public MainForm()
        {
            InitializeComponent();
            InitializeDataTables();
        }

        private void InitializeDataTables()
        {
            // Таблица перегрузок
            dtOverloads.Columns.Add("Подстанция", typeof(string));
            dtOverloads.Columns.Add("Ток сумм. (А)", typeof(double));
            dtOverloads.Columns.Add("I ном (А)", typeof(int));
            dtOverloads.Columns.Add("Загрузка (%)", typeof(double));
            dtOverloads.Columns.Add("Потребителей", typeof(int));

            // Таблица напряжения
            dtVoltage.Columns.Add("Подстанция", typeof(string));
            dtVoltage.Columns.Add("Потребитель", typeof(string));
            dtVoltage.Columns.Add("U (кВ)", typeof(double));
            dtVoltage.Columns.Add("Отклонение (%)", typeof(double));
            dtVoltage.Columns.Add("Статус", typeof(string));
        }

        private void btnLoadFile_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Excel Files|*.xlsx;*.xls";
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    txtFilePath.Text = ofd.FileName;
                    lblStatus.Text = "Файл выбран. Нажмите 'Рассчитать'.";
                }
            }
        }

        private void btnCalculate_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(txtFilePath.Text) || !File.Exists(txtFilePath.Text))
            {
                MessageBox.Show("Выберите корректный файл Excel!", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                lblStatus.Text = "Идет расчет...";
                Application.DoEvents(); // Обновляем интерфейс

                var results = AnalyzeNetwork(txtFilePath.Text);

                dtOverloads.Clear();
                dtVoltage.Clear();

                foreach (var item in results.Overloads)
                {
                    dtOverloads.Rows.Add(item.Substation, item.TotalCurrent, item.I nominal, item.LoadPercent, item.ConsumerCount);
                }

                foreach (var item in results.VoltageIssues)
                {
                    dtVoltage.Rows.Add(item.Substation, item.Consumer, item.Voltage, item.Deviation, item.Status);
                }

                dgvOverloads.DataSource = dtOverloads;
                dgvVoltage.DataSource = dtVoltage;

                // Формируем сводку
                txtSummary.Text = $"АНАЛИЗ ЗАВЕРШЕН\n" +
                                  $"------------------\n" +
                                  $"Всего подстанций: {results.TotalSubs}\n" +
                                  $"Перегружено ТП: {results.Overloads.Count}\n" +
                                  $"Нарушений напряжения: {results.VoltageIssues.Count}\n" +
                                  $"Дата: {DateTime.Now}";

                lblStatus.Text = "Готово!";
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка при расчете: {ex.Message}", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
                lblStatus.Text = "Ошибка расчета.";
            }
        }

        private (List<OverloadInfo> Overloads, List<VoltageIssue> VoltageIssues, int TotalSubs) AnalyzeNetwork(string filePath)
        {
            var overloads = new List<OverloadInfo>();
            var voltageIssues = new List<VoltageIssue>();

            // Чтение Excel через EPPlus
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using (var package = new ExcelPackage(new FileInfo(filePath)))
            {
                var worksheet = package.Workbook.Worksheets[0]; // Берем первый лист
                var rows = worksheet.Dimension.Rows;

                // Простой парсинг: предполагаем, что столбцы идут в порядке: Sub, Cons, Volt, Curr
                // В реальном проекте лучше искать заголовки по именам
                var subData = new Dictionary<string, List<double>>(); // Key: SubName, Value: List of Currents
                var allConsumers = new List<(string Sub, string Cons, double Volt)>();

                for (int row = 2; row <= rows; row++) // Начинаем со 2-й строки (пропускаем заголовок)
                {
                    string subName = worksheet.Cells[row, 1].Text;
                    string consName = worksheet.Cells[row, 2].Text;

                    if (!double.TryParse(worksheet.Cells[row, 3].Text.Replace('.', ','), out double voltage)) continue;
                    if (!double.TryParse(worksheet.Cells[row, 4].Text.Replace('.', ','), out double current)) continue;

                    if (!subData.ContainsKey(subName))
                        subData[subName] = new List<double>();

                    subData[subName].Add(current);
                    allConsumers.Add((subName, consName, voltage));
                }

                // Анализ перегрузок
                foreach (var sub in subData)
                {
                    double totalI = sub.Value.Sum();
                    double loadPct = (totalI / I_NOMINAL_DEFAULT) * 100;

                    if (loadPct > 100)
                    {
                        overloads.Add(new OverloadInfo
                        {
                            Substation = sub.Key,
                            TotalCurrent = Math.Round(totalI, 2),
                            INominal = I_NOMINAL_DEFAULT,
                            LoadPercent = Math.Round(loadPct, 1),
                            ConsumerCount = sub.Value.Count
                        });
                    }
                }

                // Анализ напряжения
                foreach (var c in allConsumers)
                {
                    double deviation = ((c.Volt - V_NOMINAL) / V_NOMINAL) * 100;
                    string status = "НОРМА";

                    if (c.Volt < V_NOMINAL * 0.9) status = "КРИТ. НИЗКОЕ";
                    else if (c.Volt < V_NOMINAL * 0.95) status = "НИЗКОЕ";
                    else if (c.Volt > V_NOMINAL * 1.1) status = "КРИТ. ВЫСОКОЕ";
                    else if (c.Volt > V_NOMINAL * 1.05) status = "ВЫСОКОЕ";

                    if (status != "НОРМА")
                    {
                        voltageIssues.Add(new VoltageIssue
                        {
                            Substation = c.Sub,
                            Consumer = c.Cons,
                            Voltage = c.Volt,
                            Deviation = Math.Round(deviation, 2),
                            Status = status
                        });
                    }
                }

                return (overloads, voltageIssues, subData.Count);
            }
        }
    }

    // Вспомогательные классы
    public class OverloadInfo
    {
        public string Substation { get; set; }
        public double TotalCurrent { get; set; }
        public int INominal { get; set; }
        public double LoadPercent { get; set; }
        public int ConsumerCount { get; set; }
    }

    public class VoltageIssue
    {
        public string Substation { get; set; }
        public string Consumer { get; set; }
        public double Voltage { get; set; }
        public double Deviation { get; set; }
        public string Status { get; set; }
    }
}