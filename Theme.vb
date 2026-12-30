Imports System.Drawing
Imports System.Windows.Forms

''' <summary>Colors and controls shared by the two windows.</summary>
Friend Module Theme
    Public ReadOnly Back As Color = Color.FromArgb(15, 17, 21)
    Public ReadOnly Panel As Color = Color.FromArgb(26, 29, 36)
    Public ReadOnly Text As Color = Color.FromArgb(242, 244, 248)
    Public ReadOnly Muted As Color = Color.FromArgb(163, 171, 186)
    Public ReadOnly Accent As Color = Color.FromArgb(61, 104, 232)
    Public ReadOnly Problem As Color = Color.FromArgb(255, 138, 138)

    Public Function Label(text As String, size As Single, color As Color, Optional style As FontStyle = FontStyle.Regular) As Label
        Return New Label With {.Text = text, .Font = New Font("Segoe UI", size, style), .ForeColor = color, .AutoSize = True, .MaximumSize = New Size(360, 0), .Margin = New Padding(-3, 0, 0, 8)}
    End Function

    ''' <summary>One control under the other.</summary>
    Public Function Column(ParamArray controls As Control()) As FlowLayoutPanel
        Dim panel As New FlowLayoutPanel With {.FlowDirection = FlowDirection.TopDown, .WrapContents = False, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink, .Padding = New Padding(28, 24, 28, 28)}
        panel.Controls.AddRange(controls)
        Return panel
    End Function
End Module
