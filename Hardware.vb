Imports System.Net.NetworkInformation
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports Microsoft.Win32

''' <summary>
''' CC-HWID: identifies this computer by several independent parts instead of a single value.
'''
''' Each part is hashed together with the application name, so serial numbers never leave the
''' computer. The server recognises the computer while most of its parts are the same: a new disk,
''' more memory or a reinstalled Windows do not need a reset. Nothing is stored on the computer, so
''' there is nothing to delete to look like a new one. It does not need administrator rights.
''' </summary>
Friend Module Hardware
    ''' <summary>How many values are kept for each code. The codes and these limits are fixed by the server.</summary>
    Private ReadOnly Limits As New Dictionary(Of String, Integer) From {{"sm", 1}, {"bb", 1}, {"dk", 3}, {"rm", 4}, {"cp", 1}, {"gp", 2}, {"mc", 3}, {"os", 1}}

    ''' <summary>Many boards leave texts such as "Default string": they would be equal on thousands of computers.</summary>
    Private ReadOnly Placeholders As New Regex("^(TOBEFILLED.*|DEFAULTSTRING|SYSTEMSERIALNUMBER|(BASE|MOTHER)?BOARDSERIAL.*|SERIALNUMBER|NONE|NOTSPECIFIED|NOTAPPLICABLE|NOTAVAILABLE|NOTPROVIDED|UNKNOWN|INVALID|EMPTY|OEM|0?123456789.*|03000200040005000006000700080009)$")
    Private ReadOnly VirtualMakers As String() = {"005056", "000C29", "000569", "080027", "00155D", "001C42"}

    Private Declare Function GetSystemFirmwareTable Lib "kernel32.dll" (provider As UInteger, table As UInteger, buffer As Byte(), size As UInteger) As UInteger

    Public Function Id(appName As String) As String
        Dim parts As New SortedDictionary(Of String, SortedSet(Of String))(StringComparer.Ordinal)
        Dim add As Action(Of String, String) =
            Sub(code, value)
                Dim clean = Regex.Replace(If(value, "").Trim(), "\s+", " ").ToUpperInvariant()
                If Not IsReal(clean) Then Return
                If Not parts.ContainsKey(code) Then parts(code) = New SortedSet(Of String)(StringComparer.Ordinal)
                Dim hash = SHA256.HashData(Encoding.UTF8.GetBytes(String.Join(vbLf, "cchwid1", appName, code, clean)))
                parts(code).Add(code & Convert.ToHexString(hash).ToLowerInvariant().Substring(0, 20))
            End Sub

        ReadFirmware(add)
        ReadRegistry(add)
        For Each card In NetworkInterface.GetAllNetworkInterfaces()
            Dim address = card.GetPhysicalAddress().ToString()
            Dim isCard = card.NetworkInterfaceType = NetworkInterfaceType.Ethernet OrElse card.NetworkInterfaceType = NetworkInterfaceType.Wireless80211
            If isCard AndAlso IsPhysicalAddress(address) Then add("mc", address)
        Next
        Return "cch1." & String.Join(".", parts.SelectMany(Function(part) part.Value.Take(Limits(part.Key))))
    End Function

    Private Function IsReal(value As String) As Boolean
        Dim serial = Regex.Replace(value.Substring(value.LastIndexOf("|"c) + 1), "[^A-Z0-9]", "")
        Return serial.Length >= 4 AndAlso serial.Distinct().Count() > 1 AndAlso Not Placeholders.IsMatch(serial)
    End Function

    ''' <summary>Random addresses (second bit of the first byte) and virtual machine or VPN adapters change too often.</summary>
    Private Function IsPhysicalAddress(mac As String) As Boolean
        Return mac.Length = 12 AndAlso (Convert.ToByte(mac.Substring(0, 2), 16) And 3) = 0 AndAlso Not VirtualMakers.Contains(mac.Substring(0, 6))
    End Function

    ''' <summary>
    ''' The firmware table (SMBIOS), asked to Windows directly. The copy in the registry has the serial numbers removed.
    ''' It is a list of structures: 1 = system, 2 = motherboard, 4 = processor, 17 = memory module.
    ''' </summary>
    Private Sub ReadFirmware(add As Action(Of String, String))
        Const Smbios As UInteger = &H52534D42UI
        Dim data(CInt(GetSystemFirmwareTable(Smbios, 0, Nothing, 0)) - 1) As Byte
        GetSystemFirmwareTable(Smbios, 0, data, CUInt(data.Length))

        Dim start = 8
        While start + 4 <= data.Length
            Dim type = data(start)
            Dim length = CInt(data(start + 1))
            If length < 4 OrElse start + length > data.Length OrElse type = 127 Then Return
            Dim texts As New List(Of String)
            Dim position = start + length
            While position < data.Length AndAlso data(position) <> 0
                Dim last = Array.IndexOf(data, CByte(0), position)
                If last < 0 Then Return
                texts.Add(Encoding.Latin1.GetString(data, position, last - position).Trim())
                position = last + 1
            End While
            Dim first = start
            Dim text = Function(offset As Integer) As String
                           If offset >= length Then Return ""
                           Dim index = CInt(data(first + offset))
                           Return If(index > 0 AndAlso index <= texts.Count, texts(index - 1), "")
                       End Function

            If type = 1 AndAlso length >= 24 Then add("sm", Convert.ToHexString(data, start + 8, 16))
            If type = 2 Then add("bb", text(5) & "|" & text(7))
            If type = 4 AndAlso length >= 17 Then add("cp", Convert.ToHexString(data, start + 8, 8) & "|" & text(16))
            If type = 17 Then add("rm", text(&H1A) & "|" & text(&H18))
            start = If(texts.Count = 0, position + 2, position + 1)
        End While
    End Sub

    Private Sub ReadRegistry(add As Action(Of String, String))
        Using scsi = Registry.LocalMachine.OpenSubKey("HARDWARE\DEVICEMAP\Scsi")
            If scsi IsNot Nothing Then ReadDisks(scsi, add)
        End Using
        Using displays = Registry.LocalMachine.OpenSubKey("SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")
            For Each name In If(displays?.GetSubKeyNames(), {}).Where(Function(key) key.All(AddressOf Char.IsDigit))
                Using display = displays.OpenSubKey(name)
                    Dim device = TryCast(display?.GetValue("MatchingDeviceId"), String)
                    If device IsNot Nothing AndAlso device.StartsWith("pci", StringComparison.OrdinalIgnoreCase) Then add("gp", device)
                End Using
            Next
        End Using
        Using machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey("SOFTWARE\Microsoft\Cryptography")
            add("os", TryCast(machine?.GetValue("MachineGuid"), String))
        End Using
    End Sub

    Private Sub ReadDisks(key As RegistryKey, add As Action(Of String, String))
        Dim isDisk = TryCast(If(key.GetValue("DeviceType"), key.GetValue("Type")), String) = "DiskPeripheral"
        Dim isUsb = If(TryCast(key.GetValue("Identifier"), String), "").StartsWith("USB", StringComparison.OrdinalIgnoreCase)
        If isDisk AndAlso Not isUsb Then add("dk", TryCast(key.GetValue("SerialNumber"), String))
        For Each name In key.GetSubKeyNames()
            Using child = key.OpenSubKey(name)
                If child IsNot Nothing Then ReadDisks(child, add)
            End Using
        Next
    End Sub
End Module
