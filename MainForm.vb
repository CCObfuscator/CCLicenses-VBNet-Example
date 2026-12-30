Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Your program. It is only created with a valid license.</summary>
Friend NotInheritable Class MainForm
    Inherits Form

    Private ReadOnly _client As CCLicensesClient
    Private ReadOnly _guard As LicenseGuard
    Friend ReadOnly Status As Label = Theme.Label("", 10, Theme.Muted)

    ''' <summary>Why the license stopped, or an empty text if the user closed the window.</summary>
    Public Property LostReason As String = ""

    Public Sub New(client As CCLicensesClient, guard As LicenseGuard)
        _client = client
        _guard = guard
        Text = "Licensed app"
        BackColor = Theme.Back
        ClientSize = New Size(640, 400)
        StartPosition = FormStartPosition.CenterScreen
        Status.Text = $"License active until {guard.ExpiresAt.LocalDateTime:g}"
        Controls.Add(Theme.Column(Theme.Label("Your program starts here", 16, Theme.Text, FontStyle.Bold), Status))
        AddHandler guard.Lost, AddressOf OnLost
        ' Tip: keep something the program needs on the server, such as a variable or a file, and ask for it here:
        '   Dim settings = Await client.GetVariableAsync("settings")
    End Sub

    ''' <summary>Called from another thread, so it goes through BeginInvoke.</summary>
    Private Sub OnLost(reason As String)
        BeginInvoke(Sub()
                        LostReason = reason ' in a real program: save the user's work first
                        Close()
                    End Sub)
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        MyBase.OnFormClosed(e)
        _guard.Dispose()
        ' Waits a little, because the program may be ending. Without an answer, the session ends by itself.
        Try
            Task.Run(Function() _client.LogoutAsync()).Wait(TimeSpan.FromSeconds(3))
        Catch ex As AggregateException
        End Try
        _client.Dispose()
    End Sub
End Class
