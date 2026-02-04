# 🔍 Guia de Diagnóstico - Hardware Spoofer

## ⚠️ Por que os valores não mudam?

### **Problema 1: Registro de Disco não altera**

O registro `SYSTEM\MountedDevices` pode não estar sendo alterado por:

1. **Falta de permissões**:
   ```cmd
   # Execute como Administrador:
   reg query "HKLM\SYSTEM\MountedDevices"
   ```
   
2. **Proteção do sistema**:
   - Windows protege essa chave contra alterações não autorizadas
   - Precisa de acesso ao boot para modificar persistentemente

### **Problema 2: Placa-mãe mantém o mesmo valor**

O WMI lê **direto da BIOS/UEFI**:

```
BIOS/UEFI → ACPI Tables → WMI → Seu Software
     ↓
  (Valor Real - Não pode ser alterado via software)
```

## 🛠️ Como Diagnosticar

### **1. Verificar se o app está rodando como Admin**

```powershell
# No PowerShell como Admin:
whoami /priv
```

Se não aparecer `SeDebugPrivilege`, o app **não tem privilégios suficientes**.

### **2. Verificar se as tarefas agendadas foram criadas**

```powershell
schtasks /query | findstr "SpooferDudu"
```

**Deve mostrar:**
```
SpooferDudu_Motherboard_WMI
SpooferDudu_Motherboard_Registry
SpooferDudu_Disk___PHYSICALDRIVE0_WMI
SpooferDudu_Disk___PHYSICALDRIVE0_Registry
```

### **3. Verificar os arquivos criados**

```powershell
dir C:\ProgramData\SpooferDudu\
```

**Deve conter:**
```
motherboard_spoof.mof
motherboard_registry.ps1
disk___PHYSICALDRIVE0_spoof.mof
disk___PHYSICALDRIVE0_registry.ps1
```

### **4. Verificar logs do Debug**

No Visual Studio:
1. Abra **View → Output**
2. Selecione **Debug** no dropdown
3. Execute o spoof
4. Procure por linhas como:
   ```
   === SPOOF MOTHERBOARD START: D185B888A68487B6 ===
   WMI Hook applied
   Registry key updated: SYSTEM\CurrentControlSet\Control\SystemInformation
   === SPOOF MOTHERBOARD END ===
   ```

### **5. Verificar se o registro foi alterado**

```powershell
# Verificar motherboard:
Get-ItemProperty -Path "HKLM:\SYSTEM\CurrentControlSet\Control\SystemInformation" | Select BIOSVersion

# Verificar disco C:
$reg = Get-ItemProperty -Path "HKLM:\SYSTEM\MountedDevices" -Name "\DosDevices\C:"
[System.BitConverter]::ToString($reg.'\DosDevices\C:')
```

### **6. Executar scripts manualmente**

```powershell
# Testar o script da motherboard:
cd C:\ProgramData\SpooferDudu
.\motherboard_registry.ps1

# Testar o WMI Hook:
mofcomp.exe motherboard_spoof.mof
```

## 🎯 Limitações Técnicas

### **Por que a placa-mãe real não muda?**

O serial da placa-mãe está gravado na **EEPROM da BIOS**:

```
┌─────────────────────────────────┐
│  BIOS/UEFI Chip (Hardware)      │
│  Serial: 49AEBDC0C83FFD86        │ ← Não pode ser alterado via software
└─────────────────────────────────┘
          ↓
┌─────────────────────────────────┐
│  ACPI Tables (Boot Time)        │
│  DMI/SMBIOS Data                │
└─────────────────────────────────┘
          ↓
┌─────────────────────────────────┐
│  Windows Registry (Cache)       │
│  HARDWARE\DESCRIPTION\...       │ ← Recreado a cada boot
└─────────────────────────────────┘
          ↓
┌─────────────────────────────────┐
│  WMI (Query System)             │
│  Win32_BaseBoard.SerialNumber   │ ← Lê da ACPI, não do registro
└─────────────────────────────────┘
```

### **O que funciona:**

✅ **VolumeID** - Altera serial lógico da partição
✅ **Diskpart** - Altera assinatura MBR do disco
✅ **Registro Persistente** - Algumas chaves são persistentes
✅ **WMI Hook (temporário)** - Funciona até reiniciar

### **O que NÃO funciona:**

❌ **BIOS/UEFI Serial** - Requer ferramenta de flash de BIOS
❌ **ACPI Tables** - Só podem ser modificadas com driver de kernel
❌ **DMI/SMBIOS direto** - Protegido pelo kernel do Windows

## 🚀 Solução Definitiva (Avançado)

Para alterar **permanentemente** o serial da motherboard lido pelo WMI, você precisa:

### **Opção 1: Driver de Kernel**
Criar um driver que intercepta leituras ACPI:

```c
// Pseudo-código
NTSTATUS AcpiReadInterceptor(DEVICE_OBJECT *DeviceObject, IRP *Irp) {
    // Intercepta leitura da tabela SMBIOS
    if (TableIsBaseboard()) {
        return FAKE_SERIAL; // Retorna valor fake
    }
    return OriginalAcpiRead(DeviceObject, Irp);
}
```

### **Opção 2: Modificação da BIOS**
Usar ferramentas como **UEFITool** para editar o firmware:

⚠️ **EXTREMAMENTE PERIGOSO** - Pode brickar o sistema!

### **Opção 3: Hypervisor/VM**
Rodar o sistema em uma VM com hardware virtualizado.

## 📋 Checklist de Troubleshooting

- [ ] App rodando como **Administrador**
- [ ] Tarefas agendadas criadas
- [ ] Arquivos MOF e PS1 existem em `C:\ProgramData\SpooferDudu\`
- [ ] Logs de debug aparecem na janela Output
- [ ] Registro `SystemInformation` foi alterado
- [ ] `VolumeID64.exe` está no mesmo diretório do app
- [ ] Windows 10/11 (não funciona no Windows 7)
- [ ] UAC não está bloqueando elevação de privilégios
- [ ] Antivírus não está bloqueando modificações de registro

## 🔧 Comandos Úteis

### Limpar tudo e começar de novo:

```powershell
# Remover tarefas agendadas
schtasks /delete /tn "SpooferDudu_Motherboard_WMI" /f
schtasks /delete /tn "SpooferDudu_Motherboard_Registry" /f
schtasks /delete /tn "SpooferDudu_Disk___PHYSICALDRIVE0_WMI" /f
schtasks /delete /tn "SpooferDudu_Disk___PHYSICALDRIVE0_Registry" /f

# Remover arquivos
Remove-Item -Path "C:\ProgramData\SpooferDudu" -Recurse -Force

# Reiniciar serviço WMI
net stop winmgmt /y
net start winmgmt
```

### Verificar o que o WMI está retornando:

```powershell
# Motherboard
Get-WmiObject Win32_BaseBoard | Select-Object Manufacturer, Product, SerialNumber

# Discos
Get-WmiObject Win32_DiskDrive | Select-Object DeviceID, SerialNumber

# UUID
Get-WmiObject Win32_ComputerSystemProduct | Select-Object UUID
```

## 💡 Dica Final

Se **mesmo após reiniciar** os valores não mudaram, significa que:

1. O WMI Hook não está persistindo (normal - Windows valida e remove)
2. O registro não está sendo alterado (falta de permissões)
3. As tarefas agendadas não estão executando (verificar Event Viewer)

**Para ver erros das tarefas agendadas:**

```
Event Viewer → Windows Logs → System
Filtrar por "Task Scheduler"
```
