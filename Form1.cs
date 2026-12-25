using System;
using System.Data;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using OfficeOpenXml;

namespace PowerCalkApp
{
    public partial class Form1 : Form
    {
        public Form1()
        {
            InitializeComponent();
        }

        // Метод кнопки "Загрузить"
        private void btnLoad_Click(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Excel Files|*.xlsx";
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    txtPath.Text = ofd.FileName;
                    lblStatus.Text = "Файл выбран: " + Path.GetFileName(ofd.FileName);
                }
            }
        }

        // Метод кнопки "Рассчитать"
        private void btnCalc_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(txtPath.Text) || !File.Exists(txtPath.Text))
            {
                MessageBox.Show("Выберите файл Excel!", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                lblStatus.Text = "Идет расчет...";
                Application.DoEvents();

                // Настройка лицензии EPPlus (для бесплатной версии)
                ExcelPackage.License = new OfficeOpenXml.LicenseContext(OfficeOpenXml.LicenseContext.NonCommercial);

                DataTable dt = new DataTable();
                dt.Columns.Add("Подстанция", typeof(string));
                dt.Columns.Add("Ток (А)", typeof(double));
                dt.Columns.Add("Статус", typeof(string));

                using (var package = new ExcelPackage(new FileInfo(txtPath.Text)))
                {
                    var ws = package.Workbook.Worksheets[0];
                    int rows = ws.Dimension.Rows;

                    // Словарь для суммы токов
                    var subs = new System.Collections.Generic.Dictionary<string, double>();

                    for (int i = 2; i <= rows; i++)
                    {
                        string subName = ws.Cells[i, 1].Text?.Trim();
                        string currText = ws.Cells[i, 4].Text?.Replace('.', ',');

                        if (string.IsNullOrEmpty(subName)) continue;

                        if (double.TryParse(currText, out double current))
                        {
                            if (subs.ContainsKey(subName))
                                subs[subName] += current;
                            else
                                subs.Add(subName, current);
                        }
                    }

                    // Анализ
                    foreach (var sub in subs)
                    {
                        string status = "Норма";
                        if (sub.Value > 144) status = "⚠️ ПЕРЕГРУЗКА";

                        dt.Rows.Add(sub.Key, Math.Round(sub.Value, 2), status);
                    }
                }

                dgvResults.DataSource = dt;

                // Красим перегрузки
                foreach (DataGridViewRow row in dgvResults.Rows)
                {
                    if (row.Cells["Статус"].Value.ToString().Contains("ПЕРЕГРУЗКА"))
                    {
                        row.DefaultCellStyle.BackColor = Color.LightCoral;
                    }
                }

                lblStatus.Text = "Готово!";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Ошибка: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}