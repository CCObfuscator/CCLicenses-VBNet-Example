Imports System.Windows.Forms

Friend Module Program
    <STAThread>
    Public Sub Main()
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        Application.SetHighDpiMode(HighDpiMode.SystemAware)

        Dim problem = ""
        Do
            Using login As New LoginForm(problem)
                If login.ShowDialog() <> DialogResult.OK Then Return
                Using main As New MainForm(login.Client, login.Guard)
                    Application.Run(main)
                    problem = If(main.LostReason.Length > 0, "License stopped: " & main.LostReason, "")
                End Using
            End Using
        Loop While problem.Length > 0
    End Sub
End Module
