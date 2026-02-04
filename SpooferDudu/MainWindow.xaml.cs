using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;
using Microsoft.Win32;

namespace SpooferDudu
{
    public partial class MainWindow : Window
    {
        public class DiskData : INotifyPropertyChanged
        {
            public string Label { get; set; } = "";
            public string SerialHash { get; set; } = "";
            public string PhysicalID { get; set; } = ""; // ID Físico para o WMI Hook

            private string _statusIcon = "⌛";
            public string StatusIcon { get => _statusIcon; set { _statusIcon = value; OnPropertyChanged("StatusIcon"); } }
            private Brush _statusColor = Brushes.Yellow;
            public Brush StatusColor { get => _statusColor; set { _statusColor = value; OnPropertyChanged("StatusColor"); } }
            private Visibility _statusVisibility = Visibility.Collapsed;
            public Visibility StatusVisibility { get => _statusVisibility; set { _statusVisibility = value; OnPropertyChanged("StatusVisibility"); } }

            public event PropertyChangedEventHandler? PropertyChanged;
            protected void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        private List<DiskData> currentDisks = new List<DiskData>();

        public MainWindow()
        {
            InitializeComponent();
            RefreshHardwareData();
        }

        // --- 1. COLETA DE DADOS ---
        private void RefreshHardwareData()
        {
            try
            {
                currentDisks.Clear();
                var searcher = new ManagementObjectSearcher("SELECT Name, VolumeSerialNumber FROM Win32_LogicalDisk WHERE DriveType = 3");

                foreach (ManagementObject disk in searcher.Get())
                {
                    string letter = disk["Name"]?.ToString() ?? "";
                    string volumeSerial = disk["VolumeSerialNumber"]?.ToString() ?? "00000000";
                    string physId = GetPhysicalPath(letter); // Obtém o ID físico (ex: \\.\PHYSICALDRIVE0)

                    currentDisks.Add(new DiskData
                    {
                        Label = $"Disck {letter}:",
                        SerialHash = volumeSerial.ToUpper(),
                        PhysicalID = physId
                    });
                }
                listDisks.ItemsSource = null;
                listDisks.ItemsSource = currentDisks;

                // Dados Extras - Tenta ler do registro primeiro, fallback para WMI
                txtMotherboard.Text = GetSpoofedOrRealValue("motherboard");
                txtUUID.Text = GetSpoofedOrRealValue("uuid");
                txtChassis.Text = GetSpoofedOrRealValue("chassis");
                txtBios.Text = GetSpoofedOrRealValue("bios");
                txtCpu.Text = GetSpoofedOrRealValue("cpu");
                txtMac.Text = GetSpoofedOrRealValue("mac");
            }
            catch (Exception ex) { MessageBox.Show("Erro ao carregar hardware: " + ex.Message); }
        }

        // --- MÉTODO AUXILIAR: OBTER VALOR SPOOFADO OU REAL ---
        private string GetSpoofedOrRealValue(string component)
        {
            try
            {
                switch (component.ToLower())
                {
                    case "motherboard":
                        // Tenta ler do registro persistente primeiro
                        string biosVersion = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "BIOSVersion");
                        if (!string.IsNullOrEmpty(biosVersion) && biosVersion != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"Motherboard from Registry: {biosVersion}");
                            return biosVersion;
                        }

                        // Fallback: Tenta do DeviceInformation
                        string baseBoard = GetRegistryValue(@"SOFTWARE\Microsoft\Windows\CurrentVersion\DeviceInformation", "BaseBoard");
                        if (!string.IsNullOrEmpty(baseBoard) && baseBoard != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"Motherboard from DeviceInfo: {baseBoard}");
                            return baseBoard;
                        }

                        // Último fallback: WMI (valor real da BIOS)
                        string wmiValue = GetWmi("Win32_BaseBoard", "SerialNumber");
                        System.Diagnostics.Debug.WriteLine($"Motherboard from WMI (real): {wmiValue}");
                        return ShortHash(wmiValue, 16);

                    case "uuid":
                        // Tenta ler do registro persistente primeiro
                        string regUUID = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "SystemUUID");
                        if (!string.IsNullOrEmpty(regUUID) && regUUID != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"UUID from Registry: {regUUID}");
                            return regUUID;
                        }

                        // Fallback: MachineGuid
                        string machineGuid = GetRegistryValue(@"SOFTWARE\Microsoft\Cryptography", "MachineGuid");
                        if (!string.IsNullOrEmpty(machineGuid) && machineGuid != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"UUID from MachineGuid: {machineGuid}");
                            return machineGuid;
                        }

                        // Último fallback: WMI (valor real)
                        string wmiUUID = GetWmi("Win32_ComputerSystemProduct", "UUID");
                        System.Diagnostics.Debug.WriteLine($"UUID from WMI (real): {wmiUUID}");
                        return wmiUUID;

                    case "chassis":
                        // Tenta ler do registro persistente primeiro
                        string regChassis = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "ChassisSerial");
                        if (!string.IsNullOrEmpty(regChassis) && regChassis != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"Chassis from Registry: {regChassis}");
                            return regChassis;
                        }

                        // Último fallback: WMI (valor real)
                        string wmiChassis = GetWmi("Win32_SystemEnclosure", "SerialNumber");
                        System.Diagnostics.Debug.WriteLine($"Chassis from WMI (real): {wmiChassis}");
                        return ShortHash(wmiChassis, 16);

                    case "bios":
                        // Tenta ler do registro persistente primeiro
                        string regBIOS = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "BIOSSerial");
                        if (!string.IsNullOrEmpty(regBIOS) && regBIOS != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"BIOS from Registry: {regBIOS}");
                            return regBIOS;
                        }

                        // Último fallback: WMI (valor real)
                        string wmiBIOS = GetWmi("Win32_BIOS", "SerialNumber");
                        System.Diagnostics.Debug.WriteLine($"BIOS from WMI (real): {wmiBIOS}");
                        return ShortHash(wmiBIOS, 16);

                    case "cpu":
                        // Tenta ler do registro persistente primeiro
                        string regCPU = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "ProcessorID");
                        if (!string.IsNullOrEmpty(regCPU) && regCPU != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"CPU from Registry: {regCPU}");
                            return regCPU;
                        }

                        // Último fallback: WMI (valor real)
                        string wmiCPU = GetWmi("Win32_Processor", "ProcessorId");
                        System.Diagnostics.Debug.WriteLine($"CPU from WMI (real): {wmiCPU}");
                        return ShortHash(wmiCPU, 20);

                    case "mac":
                        // Tenta ler do registro persistente primeiro
                        string regMAC = GetRegistryValue(@"SYSTEM\CurrentControlSet\Control\SystemInformation", "MACAddress");
                        if (!string.IsNullOrEmpty(regMAC) && regMAC != "0")
                        {
                            System.Diagnostics.Debug.WriteLine($"MAC from Registry: {regMAC}");
                            return regMAC;
                        }

                        // Último fallback: WMI (valor real)
                        string wmiMAC = GetWmi("Win32_NetworkAdapterConfiguration WHERE IPEnabled = True", "MACAddress");
                        System.Diagnostics.Debug.WriteLine($"MAC from WMI (real): {wmiMAC}");
                        return wmiMAC.Replace(":", "").ToUpper();

                    default:
                        return "";
                }
            }
            catch
            {
                return "";
            }
        }

        // --- MÉTODO AUXILIAR: LER VALOR DO REGISTRO ---
        private string GetRegistryValue(string keyPath, string valueName)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(keyPath, false))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(valueName);
                        return value?.ToString()?.Trim() ?? "";
                    }
                }
            }
            catch { }
            return "";
        }

        // --- 2. PREPARAÇÃO DO WMI HOOK (MOF) ---
        private async Task ApplyWmiHook(string physicalDrivePath, string newSerial)
        {
            if (string.IsNullOrEmpty(physicalDrivePath)) return;

            await Task.Run(() =>
            {
                string escapedId = physicalDrivePath.Replace("\\", "\\\\");
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_DiskDrive
{{
    DeviceID = ""{escapedId}"";
    SerialNumber = ""{newSerial}"";
}};";
                // Salva permanentemente
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);

                string diskId = physicalDrivePath.Replace("\\", "_").Replace(".", "");
                string mofPath = Path.Combine(permanentPath, $"disk_{diskId}_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();

                    // Instala tarefa para reaplicar no boot
                    InstallBootTask($"SpooferDudu_Disk_{diskId}", mofPath);
                }
                catch { }
            });
        }

        private async Task ApplyMotherboardWmiHook(string newSerial)
        {
            await Task.Run(() =>
            {
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_BaseBoard
{{
    Tag = ""Base Board"";
    SerialNumber = ""{newSerial}"";
}};";
                // Salva em local permanente
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "motherboard_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    // Aplica imediatamente
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();

                    // Instala tarefa agendada para reaplicar no boot
                    InstallBootTask("SpooferDudu_Motherboard_WMI", mofPath);
                }
                catch { }
            });
        }

        // --- 2BB. MÉTODO AUXILIAR: CRIAR SCRIPT POWERSHELL PARA REGISTRO PERSISTENTE ---
        private string CreateRegistryBootScript(string scriptName, Dictionary<string, Dictionary<string, object>> registryChanges)
        {
            StringBuilder psScript = new StringBuilder();
            psScript.AppendLine("# SpooferDudu - Registry Persistence Script");
            psScript.AppendLine("# Auto-generated - Do not edit manually");
            psScript.AppendLine();

            foreach (var keyPath in registryChanges.Keys)
            {
                psScript.AppendLine($"try {{");
                psScript.AppendLine($"    $key = 'HKLM:\\{keyPath}'");
                psScript.AppendLine($"    if (-not (Test-Path $key)) {{ New-Item -Path $key -Force | Out-Null }}");

                foreach (var value in registryChanges[keyPath])
                {
                    string valueName = value.Key;
                    object valueData = value.Value;

                    if (valueData is byte[])
                    {
                        byte[] bytes = (byte[])valueData;
                        string hexString = BitConverter.ToString(bytes).Replace("-", ",0x");
                        psScript.AppendLine($"    Set-ItemProperty -Path $key -Name '{valueName}' -Value ([byte[]](0x{hexString})) -Type Binary -Force");
                    }
                    else if (valueData is string)
                    {
                        psScript.AppendLine($"    Set-ItemProperty -Path $key -Name '{valueName}' -Value '{valueData}' -Type String -Force");
                    }
                }

                psScript.AppendLine($"}} catch {{ Write-Host \"Error: $_\" }}");
                psScript.AppendLine();
            }

            string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
            Directory.CreateDirectory(permanentPath);
            string scriptPath = Path.Combine(permanentPath, $"{scriptName}.ps1");
            File.WriteAllText(scriptPath, psScript.ToString());

            return scriptPath;
        }

        // --- 2BC. MÉTODO AUXILIAR: INSTALAR TAREFA PARA SCRIPT POWERSHELL ---
        private void InstallPowerShellBootTask(string taskName, string scriptPath)
        {
            try
            {
                string taskXml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>
    <BootTrigger>
      <Enabled>true</Enabled>
      <Delay>PT10S</Delay>
    </BootTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT2M</ExecutionTimeLimit>
    <Priority>4</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>powershell.exe</Command>
      <Arguments>-ExecutionPolicy Bypass -NoProfile -WindowStyle Hidden -File ""{scriptPath}""</Arguments>
    </Exec>
  </Actions>
</Task>";

                string xmlPath = Path.Combine(Path.GetTempPath(), $"{taskName}.xml");
                File.WriteAllText(xmlPath, taskXml);

                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Create /TN \"{taskName}\" /XML \"{xmlPath}\" /F",
                    CreateNoWindow = true,
                    UseShellExecute = false
                };
                using (var p = Process.Start(psi)) p?.WaitForExit();

                if (File.Exists(xmlPath)) File.Delete(xmlPath);
                System.Diagnostics.Debug.WriteLine($"PowerShell boot task installed: {taskName}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"PowerShell task creation error: {ex.Message}");
            }
        }

        // --- 2B. MÉTODO AUXILIAR: INSTALAR TAREFA AGENDADA PARA BOOT ---
        private void InstallBootTask(string taskName, string mofPath)
        {
            try
            {
                // Cria uma tarefa agendada que executa no boot
                string taskXml = $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <Triggers>
    <BootTrigger>
      <Enabled>true</Enabled>
    </BootTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>mofcomp.exe</Command>
      <Arguments>{mofPath}</Arguments>
    </Exec>
  </Actions>
</Task>";

                string xmlPath = Path.Combine(Path.GetTempPath(), $"{taskName}.xml");
                File.WriteAllText(xmlPath, taskXml);

                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = $"/Create /TN \"{taskName}\" /XML \"{xmlPath}\" /F",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true
                };
                using (var p = Process.Start(psi))
                {
                    p?.WaitForExit();
                }

                if (File.Exists(xmlPath)) File.Delete(xmlPath);
                System.Diagnostics.Debug.WriteLine($"Boot task installed: {taskName}");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Task creation error: {ex.Message}");
            }
        }

        // --- 2C. MÉTODO AUXILIAR: FORÇAR PERMISSÕES DE REGISTRO ---
        private void ForceRegistryPermission(string keyPath)
        {
            try
            {
                // Usa REG.exe para dar permissão total ao administrador
                var psi = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c reg add \"HKLM\\{keyPath}\" /f",
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    Verb = "runas"
                };
                using (var p = Process.Start(psi)) p?.WaitForExit();
            }
            catch { }
        }

        // --- 2D. MÉTODO AUXILIAR: VERIFICAR SE O VALOR FOI ALTERADO ---
        private bool VerifyRegistryValue(string keyPath, string valueName, string expectedValue)
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(keyPath, false))
                {
                    if (key != null)
                    {
                        object value = key.GetValue(valueName);
                        return value?.ToString() == expectedValue;
                    }
                }
            }
            catch { }
            return false;
        }

        // --- 2E. MÉTODO AUXILIAR: ALTERAR REGISTRO VIA POWERSHELL (Bypass de Permissões) ---
        private async Task ForceRegistryChangeViaPowerShell(string keyPath, string valueName, string newValue)
        {
            await Task.Run(() =>
            {
                try
                {
                    string psScript = $@"
Set-ItemProperty -Path 'HKLM:\{keyPath}' -Name '{valueName}' -Value '{newValue}' -Force -ErrorAction SilentlyContinue
";
                    string scriptPath = Path.Combine(Path.GetTempPath(), "reg_spoof.ps1");
                    File.WriteAllText(scriptPath, psScript);

                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        Arguments = $"-ExecutionPolicy Bypass -NoProfile -File \"{scriptPath}\"",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        Verb = "runas"
                    };

                    using (var p = Process.Start(psi))
                    {
                        p?.WaitForExit();
                    }

                    if (File.Exists(scriptPath)) File.Delete(scriptPath);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"PowerShell Registry error: {ex.Message}");
                }
            });
        }

        // --- 3. CONVERSOR HEX -> BINÁRIO (Regra do Registro) ---
        private byte[] HexStringToByteArray(string hex)
        {
            hex = hex.Replace("-", "");
            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < hex.Length; i += 2)
                bytes[i / 2] = Convert.ToByte(hex.Substring(i, 2), 16);
            return bytes;
        }

        // --- 4. MÉTODO AUXILIAR: APLICAR ASSINATURA VIA DISKPART ---
        private async Task ApplyDiskSignatureViaDiskpart(string physicalDrivePath, string newSignature)
        {
            if (string.IsNullOrEmpty(physicalDrivePath)) return;

            await Task.Run(() =>
            {
                try
                {
                    // Extrai o número do disco (ex: \\.\PHYSICALDRIVE0 -> 0)
                    string diskNumber = physicalDrivePath.Replace("\\\\.\\PHYSICALDRIVE", "");

                    // Converte a assinatura para formato Little-Endian decimal
                    string sig = newSignature.Substring(0, Math.Min(8, newSignature.Length));
                    uint signatureInt = 0;

                    // Converte hex para uint (Little-Endian)
                    for (int i = 0; i < 4 && i * 2 + 1 < sig.Length; i++)
                    {
                        byte b = Convert.ToByte(sig.Substring(i * 2, 2), 16);
                        signatureInt |= (uint)(b << (i * 8));
                    }

                    // Cria script do diskpart
                    string diskpartScript = $@"select disk {diskNumber}
uniqueid disk id={signatureInt:X8}
";

                    string scriptPath = Path.Combine(Path.GetTempPath(), "diskpart_spoof.txt");
                    File.WriteAllText(scriptPath, diskpartScript);

                    var psi = new ProcessStartInfo
                    {
                        FileName = "diskpart.exe",
                        Arguments = $"/s \"{scriptPath}\"",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };

                    using (var p = Process.Start(psi))
                    {
                        p?.WaitForExit();
                    }

                    if (File.Exists(scriptPath)) File.Delete(scriptPath);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Diskpart error: {ex.Message}");
                }
            });
        }

        // --- EVENTOS DE UI ---
        private void btnPreview_Click(object sender, RoutedEventArgs e)
        {
            List<DiskData> preview = new List<DiskData>();
            foreach (var d in currentDisks)
            {
                string novoHash = Guid.NewGuid().ToString().Replace("-", "").Substring(0, 8).ToUpper();
                preview.Add(new DiskData { Label = d.Label, SerialHash = novoHash });
            }

            listDisksPreview.ItemsSource = preview;
            preMotherboard.Text = ShortHash(Guid.NewGuid().ToString(), 16);
            preUUID.Text = Guid.NewGuid().ToString().ToUpper();
            preChassis.Text = ShortHash(Guid.NewGuid().ToString(), 16);
            preBios.Text = ShortHash(Guid.NewGuid().ToString(), 16);
            preCpu.Text = ShortHash(Guid.NewGuid().ToString(), 20);
            preMac.Text = GenerateMac();

            btnSpoofar.IsEnabled = true;
            btnSpoofar.Opacity = 1.0;
        }

        private async void btnSpoof_Click(object sender, RoutedEventArgs e)
        {
            btnSave_Click(null, null);
            btnSpoofar.IsEnabled = false;
            btnSpoofar.Content = "SPOOFING...";

            if (listDisksPreview.ItemsSource is List<DiskData> previewList)
            {
                for (int i = 0; i < currentDisks.Count; i++)
                {
                    await SpoofDiskTask(currentDisks[i], previewList[i].SerialHash);
                }
            }

            await ExecutarTarefaComValidacao(stUUID, () => SpoofUUIDTask(preUUID.Text));
            await ExecutarTarefaComValidacao(stMB, () => SpoofMotherboardTask(preMotherboard.Text));
            await ExecutarTarefaComValidacao(stChassis, () => SpoofChassisTask(preChassis.Text));
            await ExecutarTarefaComValidacao(stBios, () => SpoofBIOSTask(preBios.Text));
            await ExecutarTarefaComValidacao(stCpu, () => SpoofCPUTask(preCpu.Text));
            await ExecutarTarefaComValidacao(stMac, () => SpoofMACTask(preMac.Text));

            btnSpoofar.Content = "REINICIANDO WMI...";

            // Força reinício do serviço WMI
            await ForceWmiReset();
            await Task.Delay(2000);

            btnSpoofar.Content = "ATUALIZANDO DADOS...";

            // Atualiza a interface com os novos valores
            Dispatcher.Invoke(() => RefreshHardwareData());
            await Task.Delay(1000);

            btnSpoofar.Content = "CONCLUÍDO!";
            btnSpoofar.IsEnabled = true;

            MessageBox.Show("Alterações aplicadas com sucesso!\n\n⚠️ IMPORTANTE: Você DEVE reiniciar o sistema agora para:\n- Aplicar mudanças no registro\n- Atualizar cache do sistema\n- Validar novos IDs de hardware\n\nClique em OK e reinicie manualmente.", "Sucesso - Reinicialização Necessária", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // --- MÉTODO AUXILIAR: FORÇAR RESET DO WMI ---
        private async Task ForceWmiReset()
        {
            await Task.Run(() =>
            {
                try
                {
                    // Para o serviço WMI
                    var psiStop = new ProcessStartInfo
                    {
                        FileName = "net.exe",
                        Arguments = "stop winmgmt /y",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        Verb = "runas"
                    };
                    using (var p = Process.Start(psiStop)) p?.WaitForExit();

                    Thread.Sleep(1000);

                    // Inicia o serviço WMI
                    var psiStart = new ProcessStartInfo
                    {
                        FileName = "net.exe",
                        Arguments = "start winmgmt",
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        Verb = "runas"
                    };
                    using (var p = Process.Start(psiStart)) p?.WaitForExit();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"WMI reset error: {ex.Message}");
                }
            });
        }

        // --- LÓGICA CORE: MOTHERBOARD ---
        private async Task SpoofMotherboardTask(string newSerial)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF MOTHERBOARD START: {newSerial} ===");

                // A. WMI Hook (Win32_BaseBoard) + Tarefa Agendada
                await ApplyMotherboardWmiHook(newSerial);
                System.Diagnostics.Debug.WriteLine("WMI Hook applied");

                // B. Preparar alterações de registro para persistência
                var registryChanges = new Dictionary<string, Dictionary<string, object>>();

                // B1. HARDWARE\DESCRIPTION\System\BIOS (Volátil - precisa reaplicar)
                registryChanges[@"HARDWARE\DESCRIPTION\System\BIOS"] = new Dictionary<string, object>
                {
                    { "BaseBoardManufacturer", "Spoofed" },
                    { "BaseBoardProduct", "Spoofed Board" },
                    { "BaseBoardVersion", newSerial }
                };

                // B2. SYSTEM\CurrentControlSet\Control\SystemInformation (Persistente)
                registryChanges[@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                {
                    { "SystemManufacturer", "Spoofed Inc." },
                    { "SystemProductName", "Spoofed Board" },
                    { "BIOSVersion", newSerial },
                    { "BIOSReleaseDate", DateTime.Now.ToString("MM/dd/yyyy") }
                };

                // B3. SOFTWARE\Microsoft\Windows\CurrentVersion\DeviceInformation
                registryChanges[@"SOFTWARE\Microsoft\Windows\CurrentVersion\DeviceInformation"] = new Dictionary<string, object>
                {
                    { "BaseBoard", newSerial },
                    { "Manufacturer", "Spoofed" }
                };

                // B4. SYSTEM\CurrentControlSet\Services\mssmbios\Data
                byte[] smbiosData = Encoding.ASCII.GetBytes($"SPOOFED:{newSerial}");
                registryChanges[@"SYSTEM\CurrentControlSet\Services\mssmbios\Data"] = new Dictionary<string, object>
                {
                    { "SMBiosData", smbiosData }
                };

                // C. Aplica imediatamente com validação
                int successCount = 0;
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        if (value.Value is byte[])
                                            key.SetValue(value.Key, value.Value, RegistryValueKind.Binary);
                                        else
                                            key.SetValue(value.Key, value.Value, RegistryValueKind.String);

                                        successCount++;
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"Registry key updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                System.Diagnostics.Debug.WriteLine($"Registry values set: {successCount}");

                // D. Cria script PowerShell e tarefa agendada para persistência
                try
                {
                    string scriptPath = CreateRegistryBootScript("motherboard_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_Motherboard_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"Boot script created: {scriptPath}");
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Registry persistence error: {ex.Message}");
                }

                // E. SYSTEM\HardwareConfig (Atualiza cada GUID)
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\HardwareConfig", true))
                    {
                        if (key != null)
                        {
                            foreach (string subKeyName in key.GetSubKeyNames())
                            {
                                using (RegistryKey subKey = key.OpenSubKey(subKeyName, true))
                                {
                                    if (subKey != null)
                                    {
                                        subKey.SetValue("BaseBoardProduct", newSerial, RegistryValueKind.String);
                                        subKey.SetValue("BIOSVendor", "Spoofed", RegistryValueKind.String);
                                        subKey.Flush();
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF MOTHERBOARD END ===");
            });
        }

        // --- LÓGICA CORE: UUID ---
        private async Task SpoofUUIDTask(string newUUID)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF UUID START: {newUUID} ===");

                // A. WMI Hook (Win32_ComputerSystemProduct)
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_ComputerSystemProduct
{{
    UUID = ""{newUUID}"";
}};";
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "uuid_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    InstallBootTask("SpooferDudu_UUID_WMI", mofPath);
                    System.Diagnostics.Debug.WriteLine("UUID WMI Hook applied");
                }
                catch { }

                // B. Registro persistente
                var registryChanges = new Dictionary<string, Dictionary<string, object>>
                {
                    [@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                    {
                        { "SystemUUID", newUUID },
                        { "ComputerHardwareId", newUUID }
                    },
                    [@"SOFTWARE\Microsoft\Cryptography"] = new Dictionary<string, object>
                    {
                        { "MachineGuid", newUUID }
                    }
                };

                // C. Aplica imediatamente
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        key.SetValue(value.Key, value.Value, RegistryValueKind.String);
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"UUID Registry updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"UUID Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                // D. Script de boot
                try
                {
                    string scriptPath = CreateRegistryBootScript("uuid_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_UUID_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"UUID Boot script created: {scriptPath}");
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF UUID END ===");
            });
        }

        // --- LÓGICA CORE: CHASSIS ---
        private async Task SpoofChassisTask(string newSerial)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF CHASSIS START: {newSerial} ===");

                // A. WMI Hook (Win32_SystemEnclosure)
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_SystemEnclosure
{{
    Tag = ""Chassis Asset Tag"";
    SerialNumber = ""{newSerial}"";
}};";
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "chassis_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    InstallBootTask("SpooferDudu_Chassis_WMI", mofPath);
                    System.Diagnostics.Debug.WriteLine("Chassis WMI Hook applied");
                }
                catch { }

                // B. Registro persistente
                var registryChanges = new Dictionary<string, Dictionary<string, object>>
                {
                    [@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                    {
                        { "ChassisSerial", newSerial },
                        { "ChassisAssetTag", newSerial }
                    },
                    [@"HARDWARE\DESCRIPTION\System\BIOS"] = new Dictionary<string, object>
                    {
                        { "SystemSKU", newSerial }
                    }
                };

                // C. Aplica imediatamente
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        key.SetValue(value.Key, value.Value, RegistryValueKind.String);
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"Chassis Registry updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Chassis Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                // D. Script de boot
                try
                {
                    string scriptPath = CreateRegistryBootScript("chassis_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_Chassis_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"Chassis Boot script created: {scriptPath}");
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF CHASSIS END ===");
            });
        }

        // --- LÓGICA CORE: BIOS ---
        private async Task SpoofBIOSTask(string newSerial)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF BIOS START: {newSerial} ===");

                // A. WMI Hook (Win32_BIOS)
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_BIOS
{{
    SerialNumber = ""{newSerial}"";
}};";
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "bios_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    InstallBootTask("SpooferDudu_BIOS_WMI", mofPath);
                    System.Diagnostics.Debug.WriteLine("BIOS WMI Hook applied");
                }
                catch { }

                // B. Registro persistente
                var registryChanges = new Dictionary<string, Dictionary<string, object>>
                {
                    [@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                    {
                        { "BIOSSerial", newSerial },
                        { "BIOSVendor", "Spoofed BIOS Inc." }
                    },
                    [@"HARDWARE\DESCRIPTION\System\BIOS"] = new Dictionary<string, object>
                    {
                        { "BIOSSerialNumber", newSerial },
                        { "BIOSVendor", "Spoofed" }
                    }
                };

                // C. Aplica imediatamente
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        key.SetValue(value.Key, value.Value, RegistryValueKind.String);
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"BIOS Registry updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"BIOS Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                // D. Script de boot
                try
                {
                    string scriptPath = CreateRegistryBootScript("bios_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_BIOS_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"BIOS Boot script created: {scriptPath}");
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF BIOS END ===");
            });
        }

        // --- LÓGICA CORE: CPU ---
        private async Task SpoofCPUTask(string newProcessorId)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF CPU START: {newProcessorId} ===");

                // A. WMI Hook (Win32_Processor)
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_Processor
{{
    ProcessorId = ""{newProcessorId}"";
}};";
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "cpu_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    InstallBootTask("SpooferDudu_CPU_WMI", mofPath);
                    System.Diagnostics.Debug.WriteLine("CPU WMI Hook applied");
                }
                catch { }

                // B. Registro persistente
                var registryChanges = new Dictionary<string, Dictionary<string, object>>
                {
                    [@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                    {
                        { "ProcessorID", newProcessorId }
                    },
                    [@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"] = new Dictionary<string, object>
                    {
                        { "ProcessorNameString", "Spoofed Processor" },
                        { "Identifier", newProcessorId }
                    }
                };

                // C. Aplica imediatamente
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        key.SetValue(value.Key, value.Value, RegistryValueKind.String);
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"CPU Registry updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"CPU Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                // D. Script de boot
                try
                {
                    string scriptPath = CreateRegistryBootScript("cpu_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_CPU_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"CPU Boot script created: {scriptPath}");
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF CPU END ===");
            });
        }

        // --- LÓGICA CORE: MAC ADDRESS ---
        private async Task SpoofMACTask(string newMAC)
        {
            await Task.Run(async () =>
            {
                System.Diagnostics.Debug.WriteLine($"=== SPOOF MAC START: {newMAC} ===");

                // A. WMI Hook (Win32_NetworkAdapterConfiguration)
                string mofContent = $@"
#pragma namespace(""\\\\\\\\.\\\\root\\\\CIMV2"")
instance of Win32_NetworkAdapterConfiguration
{{
    MACAddress = ""{newMAC.Insert(2, ":").Insert(5, ":").Insert(8, ":").Insert(11, ":").Insert(14, ":")}"";
}};";
                string permanentPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "SpooferDudu");
                Directory.CreateDirectory(permanentPath);
                string mofPath = Path.Combine(permanentPath, "mac_spoof.mof");
                File.WriteAllText(mofPath, mofContent);

                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "mofcomp.exe",
                        Arguments = mofPath,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    InstallBootTask("SpooferDudu_MAC_WMI", mofPath);
                    System.Diagnostics.Debug.WriteLine("MAC WMI Hook applied");
                }
                catch { }

                // B. Registro persistente (SystemInformation + Network Adapters)
                var registryChanges = new Dictionary<string, Dictionary<string, object>>
                {
                    [@"SYSTEM\CurrentControlSet\Control\SystemInformation"] = new Dictionary<string, object>
                    {
                        { "MACAddress", newMAC }
                    }
                };

                // C. Aplica imediatamente
                try
                {
                    foreach (var keyPath in registryChanges.Keys)
                    {
                        try
                        {
                            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(keyPath, true))
                            {
                                if (key != null)
                                {
                                    foreach (var value in registryChanges[keyPath])
                                    {
                                        key.SetValue(value.Key, value.Value, RegistryValueKind.String);
                                    }
                                    key.Flush();
                                    System.Diagnostics.Debug.WriteLine($"MAC Registry updated: {keyPath}");
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"MAC Registry error on {keyPath}: {ex.Message}");
                        }
                    }
                }
                catch { }

                // D. Modifica adapters de rede diretamente
                try
                {
                    using (RegistryKey adapters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}", true))
                    {
                        if (adapters != null)
                        {
                            foreach (string subKeyName in adapters.GetSubKeyNames())
                            {
                                if (int.TryParse(subKeyName, out _))
                                {
                                    using (RegistryKey adapter = adapters.OpenSubKey(subKeyName, true))
                                    {
                                        if (adapter != null)
                                        {
                                            object driverDesc = adapter.GetValue("DriverDesc");
                                            if (driverDesc != null && !driverDesc.ToString().Contains("Virtual") && !driverDesc.ToString().Contains("Miniport"))
                                            {
                                                adapter.SetValue("NetworkAddress", newMAC, RegistryValueKind.String);
                                                adapter.Flush();
                                                System.Diagnostics.Debug.WriteLine($"MAC set for adapter: {driverDesc}");
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"MAC adapter error: {ex.Message}");
                }

                // E. Script de boot
                try
                {
                    string scriptPath = CreateRegistryBootScript("mac_registry", registryChanges);
                    InstallPowerShellBootTask("SpooferDudu_MAC_Registry", scriptPath);
                    System.Diagnostics.Debug.WriteLine($"MAC Boot script created: {scriptPath}");
                }
                catch { }

                System.Diagnostics.Debug.WriteLine("=== SPOOF MAC END ===");
            });
        }

        // --- LÓGICA CORE: WMI + VOLUMEID + REGISTRO BINÁRIO ---
        private async Task SpoofDiskTask(DiskData disk, string novoHash)
        {
            disk.StatusVisibility = Visibility.Visible;
            disk.StatusIcon = "⌛";
            disk.StatusColor = Brushes.Yellow;

            try
            {
                await Task.Run(async () =>
                {
                    string letter = disk.Label.Replace("Disck ", "").Replace(":", "").Trim();
                    string formattedSerial = novoHash.Substring(0, 4) + "-" + novoHash.Substring(4, 4);

                    System.Diagnostics.Debug.WriteLine($"=== SPOOF DISK {letter}: START: {novoHash} ===");

                    // A. WMI Hook (Alteração Persistente de Hardware) + Tarefa Agendada
                    await ApplyWmiHook(disk.PhysicalID, novoHash);
                    System.Diagnostics.Debug.WriteLine($"WMI Hook applied for {letter}:");

                    // B. Diskpart (Alteração Direta da Assinatura do Disco MBR)
                    await ApplyDiskSignatureViaDiskpart(disk.PhysicalID, novoHash);
                    System.Diagnostics.Debug.WriteLine($"Diskpart executed for {letter}:");

                    // C. VolumeID (Alteração Lógica da Partição)
                    var psi = new ProcessStartInfo
                    {
                        FileName = "Volumeid64.exe",
                        Arguments = $"{letter}: {formattedSerial} /accepteula",
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    using (var p = Process.Start(psi)) p?.WaitForExit();
                    System.Diagnostics.Debug.WriteLine($"VolumeID executed for {letter}:");

                    // D. Registro Binário (MountedDevices - Injeção de Assinatura MBR)
                    byte[] modifiedSignature = null;
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\MountedDevices", true))
                    {
                        if (key != null)
                        {
                            string valName = $@"\DosDevices\{letter}:";
                            byte[] valorOriginal = (byte[])key.GetValue(valName);

                            if (valorOriginal != null && valorOriginal.Length >= 12)
                            {
                                // Clona o array original para manter a estrutura de partição
                                byte[] clone = (byte[])valorOriginal.Clone();

                                // Converte apenas os primeiros 8 caracteres do hash (4 bytes)
                                string diskSignature = novoHash.Substring(0, Math.Min(8, novoHash.Length));

                                // Converte para bytes em ordem reversa (Little-Endian)
                                byte[] signatureBytes = new byte[4];
                                for (int i = 0; i < 4 && i * 2 + 1 < diskSignature.Length; i++)
                                {
                                    signatureBytes[i] = Convert.ToByte(diskSignature.Substring(i * 2, 2), 16);
                                }

                                // Inverte para Little-Endian (Windows espera assim)
                                Array.Reverse(signatureBytes);

                                // Estrutura MBR: primeiros 4 bytes são a assinatura do disco
                                for (int i = 0; i < 4; i++)
                                {
                                    clone[i] = signatureBytes[i];
                                }

                                // Grava o binário modificado
                                key.SetValue(valName, clone, RegistryValueKind.Binary);
                                key.Flush();

                                modifiedSignature = clone;

                                System.Diagnostics.Debug.WriteLine($"Registry Updated: {letter}: -> Signature: {BitConverter.ToString(signatureBytes)}");
                                System.Diagnostics.Debug.WriteLine($"Full binary: {BitConverter.ToString(clone)}");
                            }
                            else
                            {
                                System.Diagnostics.Debug.WriteLine($"Registry value not found or invalid for {letter}:");
                            }

                            // Limpa GUIDs de volumes antigos para forçar remontagem
                            foreach (string vName in key.GetValueNames().Where(n => n.Contains("Volume{") || n.Contains("#")))
                            {
                                try
                                {
                                    key.DeleteValue(vName, false);
                                    System.Diagnostics.Debug.WriteLine($"Deleted volume GUID: {vName}");
                                }
                                catch { }
                            }

                            key.Flush();
                        }
                    }

                    // E. Criar script de persistência para o registro binário
                    if (modifiedSignature != null)
                    {
                        try
                        {
                            var diskRegistryChanges = new Dictionary<string, Dictionary<string, object>>
                            {
                                [@"SYSTEM\MountedDevices"] = new Dictionary<string, object>
                                {
                                    { $@"\DosDevices\{letter}:", modifiedSignature }
                                }
                            };

                            string diskId = disk.PhysicalID.Replace("\\", "_").Replace(".", "");
                            string scriptPath = CreateRegistryBootScript($"disk_{diskId}_registry", diskRegistryChanges);
                            InstallPowerShellBootTask($"SpooferDudu_Disk_{diskId}_Registry", scriptPath);
                            System.Diagnostics.Debug.WriteLine($"Boot script created: {scriptPath}");
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Disk registry persistence error: {ex.Message}");
                        }
                    }

                    System.Diagnostics.Debug.WriteLine($"=== SPOOF DISK {letter}: END ===");
                });
                disk.StatusIcon = "✔"; disk.StatusColor = Brushes.LightGreen;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"DISK SPOOF ERROR: {ex.Message}\n{ex.StackTrace}");
                disk.StatusIcon = "✘"; disk.StatusColor = Brushes.Red;
            }
        }

        // --- UTILITÁRIOS ---
        private string GetPhysicalPath(string driveLetter)
        {
            try
            {
                var searcher = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{driveLetter}'}} WHERE AssocClass = Win32_LogicalDiskToPartition");
                foreach (ManagementObject partition in searcher.Get())
                {
                    var driveSearcher = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{partition["DeviceID"]}'}} WHERE AssocClass = Win32_DiskDriveToDiskPartition");
                    foreach (ManagementObject drive in driveSearcher.Get())
                        return drive["DeviceID"]?.ToString() ?? "";
                }
            }
            catch { }
            return "";
        }

        private string GetWmi(string table, string prop)
        {
            try
            {
                using (var s = new ManagementObjectSearcher($"SELECT {prop} FROM {table}"))
                    foreach (var obj in s.Get()) return obj[prop]?.ToString()?.Trim() ?? "";
            }
            catch { }
            return "";
        }

        private string ShortHash(string v, int len)
        {
            if (string.IsNullOrEmpty(v)) return new string('0', len);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(v));
                return BitConverter.ToString(hash).Replace("-", "").Substring(0, len);
            }
        }

        private string GenerateMac()
        {
            Random r = new Random();
            byte[] b = new byte[6]; r.NextBytes(b);
            b[0] = (byte)(b[0] & 0xFE);
            return BitConverter.ToString(b).Replace("-", "").ToUpper();
        }

        private async Task ExecutarTarefaComValidacao(TextBlock icon, Func<Task> acao)
        {
            icon.Visibility = Visibility.Visible;
            icon.Text = "⌛";
            icon.Foreground = Brushes.Yellow;

            try
            {
                await acao();
                icon.Text = "✔";
                icon.Foreground = Brushes.LightGreen;
            }
            catch
            {
                icon.Text = "✘";
                icon.Foreground = Brushes.Red;
            }
        }

        private void btnSave_Click(object? sender, RoutedEventArgs? e)
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Seriais_Originais.txt");
                File.WriteAllText(path, $"Backup Hardware: {DateTime.Now}\nUUID: {txtUUID.Text}\nMAC: {txtMac.Text}");
            }
            catch { }
        }
    }
}