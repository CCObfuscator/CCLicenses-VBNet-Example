Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Asks for the key. The program does not go past this window without a valid license.</summary>
Friend NotInheritable Class LoginForm
    Inherits Form

    Private Shared ReadOnly KeyFile As String = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LicensedApp", "license.key")

    Friend ReadOnly KeyBox As New TextBox With {.Width = 360, .MaxLength = 128, .BackColor = Theme.Panel, .ForeColor = Theme.Text, .BorderStyle = BorderStyle.FixedSingle, .Font = New Font("Segoe UI", 11), .AccessibleName = "License key", .Margin = New Padding(0, 0, 0, 12)}
    Friend ReadOnly SignInButton As New Button With {.Text = "Continue", .Width = 360, .Height = 40, .BackColor = Theme.Accent, .ForeColor = Color.White, .FlatStyle = FlatStyle.Flat, .Font = New Font("Segoe UI", 10, FontStyle.Bold), .Margin = New Padding(0, 8, 0, 0)}
    Friend ReadOnly Message As Label = Theme.Label("", 10, Theme.Problem)

    ''' <summary>Set when the license is valid.</summary>
    Public Property Client As CCLicensesClient
    Public Property Guard As LicenseGuard

    ''' <param name="problem">Why the license stopped, when it was working before.</param>
    Public Sub New(Optional problem As String = "")
        Text = "Activate your license"
        BackColor = Theme.Back
        FormBorderStyle = FormBorderStyle.FixedSingle
        MaximizeBox = False
        StartPosition = FormStartPosition.CenterScreen
        AutoSize = True
        AutoSizeMode = AutoSizeMode.GrowAndShrink
        AcceptButton = SignInButton
        SignInButton.FlatAppearance.BorderSize = 0
        Message.Text = problem
        Message.Visible = problem.Length > 0
        Controls.Add(Theme.Column(Theme.Label("Activate your license", 16, Theme.Text, FontStyle.Bold), Theme.Label("Enter the key you received with your purchase.", 10, Theme.Muted),
                                  Theme.Label("License key", 10, Theme.Text), KeyBox, Message, SignInButton))
        AddHandler SignInButton.Click, AddressOf SignIn
        If File.Exists(KeyFile) Then KeyBox.Text = File.ReadAllText(KeyFile)
        ' The key was already used on this computer: do not ask for it again.
        If KeyBox.Text.Length > 0 AndAlso problem.Length = 0 Then AddHandler Shown, AddressOf SignIn
    End Sub

    Private Async Sub SignIn(sender As Object, e As EventArgs)
        Dim key = KeyBox.Text.Trim()
        If key.Length = 0 Then
            ShowMessage("Enter your license key.")
            Return
        End If
        SignInButton.Enabled = False
        Message.Visible = False
        Dim newClient As CCLicensesClient = Nothing
        Try
            newClient = New CCLicensesClient(LicenseConfig.ApiUrl, LicenseConfig.AppName, LicenseConfig.OwnerId, LicenseConfig.PublicKey, LicenseConfig.TlsPins)
            Dim hwid = Await Task.Run(Function() Hardware.Id(LicenseConfig.AppName))
            Dim newGuard As New LicenseGuard(newClient, key, hwid, LicenseConfig.Version, ProgramFile.Hash())
            Await newGuard.StartAsync(LicenseConfig.CheckEvery)

            Directory.CreateDirectory(Path.GetDirectoryName(KeyFile))
            File.WriteAllText(KeyFile, key) ' remember it only after it worked
            Client = newClient
            Guard = newGuard
            DialogResult = DialogResult.OK
            Return
        Catch ex As LicenseException
            ShowMessage("Access denied: " & ex.Message)
        Catch ex As UntrustedServerException
            ShowMessage("The license server cannot be trusted: " & ex.Message)
        Catch ex As Exception When TypeOf ex Is HttpRequestException OrElse TypeOf ex Is TaskCanceledException
            ShowMessage("Could not reach the license server: " & ex.Message)
        Catch ex As ArgumentException
            ShowMessage(ex.Message)
        End Try
        newClient?.Dispose()
        SignInButton.Enabled = True
        KeyBox.Focus()
    End Sub

    Private Sub ShowMessage(text As String)
        Message.Text = text
        Message.Visible = True
    End Sub
End Class
