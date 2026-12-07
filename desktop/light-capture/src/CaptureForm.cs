using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LightCapture
{
    internal sealed class CaptureForm : Form
    {
        private readonly Bitmap shot;
        private readonly Action<string> notify;
        private readonly Action<Bitmap> archive;
        private readonly Action<Bitmap, bool> aiAction;
        private readonly List<Mark> marks = new List<Mark>();
        private sealed class EditSnapshot{internal Rectangle Selection;internal List<Mark> Marks;}
        private readonly List<EditSnapshot> undo=new List<EditSnapshot>();
        private bool rememberedDrag;
        private Rectangle selection, originalSelection;
        private Point start;
        private Mark current;
        private Mark selectedMark, editingText;
        private bool movingAnnotation;
        private int annotationHandle=-1;
        private Point annotationPoint;
        private Rectangle annotationBounds;
        private Tool tool = Tool.Select;
        private Color ink = Color.FromArgb(255, 81, 93);
        private int strokeWidth = 3, dragHandle = -1;
        private bool dragging, creating, moving, closing;
        private readonly Panel bar;
        private readonly FlowLayoutPanel toolRow, actionRow;
        private readonly ToolbarPreferences preferences;
        private readonly Button[] pinnedButtons = new Button[2];
        private readonly Button[] colorButtons = new Button[3];
        private readonly Button selectButton, moreButton, widthButton;
        private readonly FlowLayoutPanel colorSlots;
        private readonly Label toolStatus;
        private readonly TextSizePicker textSizePicker;
        private int textSizeBeforePicker;
        private Point textPreviewPosition;
        private readonly ToolTip tips = new ToolTip();
        private SceneTextBox textInput;
        private Point textPosition;
        private readonly Color accent = Color.FromArgb(49, 214, 157);
        private readonly Font labelFont = new Font("Microsoft YaHei UI", 10, FontStyle.Regular, GraphicsUnit.Pixel);
        private Rectangle hintArea;

        internal CaptureForm(Bitmap bitmap, Rectangle bounds, Action<string> notification, Action<Bitmap> saveToHistory,ToolbarPreferences toolbarPreferences=null, Action<Bitmap, bool> openAi=null)
        {
            shot = bitmap; notify = notification; archive = saveToHistory;
            aiAction = openAi;
            preferences = toolbarPreferences??new ToolbarPreferences(Path.Combine(Program.DataDir,"toolbar.settings"));
            ink=preferences.Colors[preferences.SelectedColor];
            Text = "轻截图 · 框选截图"; Name = "LightCaptureOverlay";
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            Bounds = bounds; TopMost = true; ShowInTaskbar = false; KeyPreview = true; DoubleBuffered = true;
            Font = new Font("Microsoft YaHei UI", 9); Cursor = Cursors.Cross; BackColor = Color.FromArgb(20, 24, 30);
            bar = new Panel { Size = new Size(484, 90), BackColor = Color.FromArgb(34, 40, 48), Visible = false, Padding = new Padding(7) };
            toolRow = new FlowLayoutPanel { Location = new Point(7, 6), Size = new Size(470, 35), WrapContents = false, BackColor = Color.Transparent };
            actionRow = new FlowLayoutPanel { Location = new Point(7, 46), Size = new Size(470, 36), WrapContents = false, BackColor = Color.Transparent };
            bar.Controls.Add(toolRow); bar.Controls.Add(actionRow); Controls.Add(bar);
            selectButton=AddButton(toolRow,"选区/编辑",78,delegate{CommitText();SetTool(Tool.Select);},"点击标注选中，拖动移动；双击文字修改；Delete 删除；空白处移动选区");
            for(int i=0;i<2;i++)
            {
                int slot=i;
                pinnedButtons[i]=AddButton(toolRow,ToolbarPreferences.ToolName(preferences.Pinned[i]),68,delegate{CommitText();SetTool(preferences.Pinned[slot]);},"短按使用；长按更换常用工具，自动记住",delegate{ShowPinnedMenu(slot);});
            }
            moreButton=AddButton(toolRow,"更多",68,delegate{ShowAllTools();},"查看全部标注工具");
            AddButton(toolRow, "撤销", 62, delegate { Undo(); }, "Ctrl+Z");
            toolStatus=new Label{AutoSize=false,Size=new Size(99,32),ForeColor=Color.FromArgb(173,185,198),TextAlign=ContentAlignment.MiddleLeft,Margin=new Padding(4,0,0,0)};toolRow.Controls.Add(toolStatus);
            colorSlots=new FlowLayoutPanel{Size=new Size(114,34),Margin=new Padding(0),WrapContents=false};actionRow.Controls.Add(colorSlots);
            for(int i=0;i<3;i++)
            {
                int slot=i;
                colorButtons[i]=AddButton(colorSlots,"●",34,delegate{SelectColor(slot);},"短按使用颜色 "+(slot+1)+"；长按改色，自动记住",delegate{CustomizeColor(slot);});
                colorButtons[i].ForeColor=preferences.Colors[i];colorButtons[i].Font=new Font("Microsoft YaHei UI",13);
            }
            widthButton = AddButton(actionRow, "粗细 3", 78, CycleSizeOrStroke, "文字：短按切换字号，长按输入或滑动调节；其他工具切换粗细",delegate{if(tool==Tool.Text)ShowTextSizePicker();else CycleSizeOrStroke();});
            AddButton(actionRow, "重选", 55, delegate { ResetSelection(); }, "清除选区和标注，重新框选");
            AddButton(actionRow, "保存", 60, delegate { Save(); }, "Ctrl+S · 保存 PNG");
            AddButton(actionRow, "取消", 55, delegate { Close(); }, "Esc / 右键");
            Button done = AddButton(actionRow, "完成 ✓", 84, delegate { Finish(); }, "Enter / 双击 / Ctrl+C · 复制截图");
            done.BackColor = accent; done.ForeColor = Color.FromArgb(13, 39, 29);
            if (aiAction != null)
            {
                bar.Height = 132;
                FlowLayoutPanel aiRow = new FlowLayoutPanel { Location = new Point(7, 88), Size = new Size(470, 36), WrapContents = false, BackColor = Color.Transparent };
                bar.Controls.Add(aiRow);
                AddButton(aiRow, "提取文字", 94, delegate { StartAi(false); }, "提取选区内的文字，需要配置 OpenAI API").Name = "ExtractCaptureText";
                AddButton(aiRow, "翻译", 76, delegate { StartAi(true); }, "提取并翻译选区，需要配置 OpenAI API").Name = "TranslateCaptureText";
                aiRow.Controls.Add(new Label { Text = "AI · 按需使用", ForeColor = Color.FromArgb(173, 185, 198), Size = new Size(160, 32), TextAlign = ContentAlignment.MiddleLeft });
            }
            textSizePicker=new TextSizePicker();Controls.Add(textSizePicker);
            textSizePicker.ValueChanged+=delegate(int value){SetTextSize(value,false);};
            textSizePicker.Confirmed+=delegate{CloseTextSizePicker(true);};
            SetTool(Tool.Select);
            Rectangle active = Screen.FromPoint(Cursor.Position).Bounds; active.Offset(-bounds.X, -bounds.Y);
            hintArea = new Rectangle(active.X + Math.Max(8, (active.Width - 460) / 2), active.Y + 28, Math.Min(460, active.Width - 16), 42);
            MouseDown += OnDown; MouseMove += OnMove; MouseUp += OnUp;
            MouseDoubleClick += OnCanvasDoubleClick;
            KeyDown += OnKeys;
        }
        private Button AddButton(FlowLayoutPanel row, string text, int width, Action action, string tip, Action longPress = null)
        {
            Button button = longPress==null ? new Button() : new LongPressButton();
            button.Text=text;button.Size=new Size(width,32);button.Margin=new Padding(1,0,3,0);
            button.FlatStyle=FlatStyle.Flat;button.BackColor=Color.FromArgb(46,54,64);button.ForeColor=Color.FromArgb(232,237,244);button.TabStop=false;button.Cursor=Cursors.Hand;
            if(longPress!=null)((LongPressButton)button).LongPressed+=delegate{longPress();};
            button.FlatAppearance.BorderSize = 0; button.Click += delegate { if(textSizePicker!=null && textSizePicker.Visible && button!=widthButton)CloseTextSizePicker(true);action(); };
            row.Controls.Add(button); tips.SetToolTip(button, tip); return button;
        }
        private void SavePreferences()
        {try{preferences.Save();}catch(IOException e){Program.Log("toolbar settings failed: "+e.Message);}catch(UnauthorizedAccessException e){Program.Log("toolbar settings failed: "+e.Message);}}
        private void SelectColor(int slot)
        {CommitText();preferences.SelectedColor=slot;ink=preferences.Colors[slot];if(selectedMark!=null && ToolbarPreferences.UsesColor(selectedMark.Tool) && selectedMark.Color!=ink){RememberEdit();selectedMark.Color=ink;}SavePreferences();RefreshToolOptions();Invalidate();}
        private void CycleSizeOrStroke()
        {
            if(tool==Tool.Text)
            {if(textSizePicker.Visible){CloseTextSizePicker(true);return;}SetTextSize(TextSize.Next(preferences.FontSize),true);}
            else{CommitText();strokeWidth=strokeWidth==3?5:strokeWidth==5?8:3;if(selectedMark!=null){RememberEdit();selectedMark.Width=strokeWidth;}RefreshToolOptions();Invalidate();}
        }
        private void SetTextSize(int value,bool persist)
        {
            int size=TextSize.Clamp(value);
            if(preferences.FontSize!=size)
            {
                preferences.FontSize=size;
                if(textInput!=null)
                {
                    int caret=textInput.SelectionStart,length=textInput.SelectionLength;
                    Font old=textInput.Font;textInput.Font=TextSize.CreateFont(size);old.Dispose();
                    UpdateEditorBackdrop();textInput.Select(caret,length);
                }
            }
            if(textInput==null && selectedMark!=null && selectedMark.Tool==Tool.Text && selectedMark.FontSize!=size){RememberEdit();selectedMark.FontSize=size;}
            if(persist)SavePreferences();RefreshToolOptions();Invalidate();
        }
        private void ShowTextSizePicker()
        {
            if(tool!=Tool.Text || !HasSelection)return;
            if(textSizePicker.Visible){textSizePicker.FocusNumber();return;}
            textSizeBeforePicker=preferences.FontSize;textSizePicker.SetValue(preferences.FontSize,false);
            Rectangle monitor=Screen.FromControl(widthButton).Bounds;monitor.Offset(-Left,-Top);
            int x=Math.Max(monitor.Left+4,Math.Min(bar.Left+colorSlots.Width,textSizePicker.Width<monitor.Width?monitor.Right-textSizePicker.Width-4:monitor.Left));
            int y=bar.Top-textSizePicker.Height-8;
            if(y<monitor.Top+4)y=bar.Bottom+8;
            y=Math.Max(monitor.Top+4,Math.Min(y,monitor.Bottom-textSizePicker.Height-4));
            textSizePicker.Location=new Point(x,y);textSizePicker.Show();textSizePicker.BringToFront();
            if(textInput!=null)UpdateEditorBackdrop();textSizePicker.FocusNumber();Invalidate();
        }
        private void CloseTextSizePicker(bool accept)
        {
            if(textSizePicker==null || !textSizePicker.Visible)return;
            if(accept)textSizePicker.CommitInput();
            textSizePicker.Hide();
            if(accept)SavePreferences();else SetTextSize(textSizeBeforePicker,false);
            if(textInput!=null){UpdateEditorBackdrop();textInput.Focus();}else Focus();
            Invalidate();
        }
        private void CustomizeColor(int slot)
        {
            CommitText();
            using(ColorDialog dialog=new ColorDialog{Color=preferences.Colors[slot],FullOpen=true,AnyColor=true})
            {if(dialog.ShowDialog(this)==DialogResult.OK){preferences.Colors[slot]=dialog.Color;SelectColor(slot);}}
        }
        private void ShowPinnedMenu(int slot)
        {
            CommitText();ContextMenuStrip menu=new ContextMenuStrip{Font=Font};
            ToolStripMenuItem title=new ToolStripMenuItem("设为常用工具 "+(slot+1)){Enabled=false};menu.Items.Add(title);
            foreach(Tool choice in ToolbarPreferences.AllTools)
            {
                Tool selected=choice;ToolStripMenuItem item=new ToolStripMenuItem(ToolbarPreferences.ToolName(choice)){Checked=preferences.Pinned[slot]==choice};
                item.Click+=delegate
                {
                    try{preferences.SetPinned(slot,selected);}catch(IOException e){Program.Log("toolbar settings failed: "+e.Message);}catch(UnauthorizedAccessException e){Program.Log("toolbar settings failed: "+e.Message);}
                    SetTool(selected);
                };menu.Items.Add(item);
            }
            menu.Closed+=delegate{BeginInvoke((Action)delegate{menu.Dispose();});};
            menu.Show(pinnedButtons[slot],new Point(0,pinnedButtons[slot].Height));
        }
        private void ShowAllTools()
        {
            CommitText();ContextMenuStrip menu=new ContextMenuStrip{Font=Font};
            foreach(Tool choice in ToolbarPreferences.AllTools)
            {
                Tool selected=choice;string name=ToolbarPreferences.ToolName(choice)+(choice==Tool.Mosaic?"（无颜色）":"");
                ToolStripMenuItem item=new ToolStripMenuItem(name){Checked=tool==choice};item.Click+=delegate{SetTool(selected);};menu.Items.Add(item);
            }
            menu.Closed+=delegate{BeginInvoke((Action)delegate{menu.Dispose();});};menu.Show(moreButton,new Point(0,moreButton.Height));
        }
        private void RefreshToolOptions()
        {
            for(int i=0;i<2;i++)
            {
                pinnedButtons[i].Text=ToolbarPreferences.ToolName(preferences.Pinned[i]);
                bool active=preferences.Pinned[i]==tool;pinnedButtons[i].BackColor=active?Color.FromArgb(37,92,76):Color.FromArgb(46,54,64);pinnedButtons[i].ForeColor=active?accent:Color.FromArgb(232,237,244);
            }
            selectButton.BackColor=tool==Tool.Select?Color.FromArgb(37,92,76):Color.FromArgb(46,54,64);
            selectButton.ForeColor=tool==Tool.Select?accent:Color.FromArgb(232,237,244);
            bool extra=tool!=Tool.Select && Array.IndexOf(preferences.Pinned,tool)<0;
            moreButton.Text=extra?ToolbarPreferences.ToolName(tool):"更多";moreButton.ForeColor=extra?accent:Color.FromArgb(232,237,244);
            toolStatus.Text=selectedMark!=null?"拖动 · Del 删除":tool==Tool.Select?"点击标注编辑":tool==Tool.Mosaic?"马赛克 · 无颜色":"当前："+ToolbarPreferences.ToolName(tool);
            // Keep the options row stable in width while hiding irrelevant color controls.
            foreach(Control control in colorSlots.Controls)control.Visible=ToolbarPreferences.UsesColor(tool);
            for(int i=0;i<3;i++){colorButtons[i].ForeColor=preferences.Colors[i];colorButtons[i].BackColor=preferences.SelectedColor==i?Color.FromArgb(76,88,102):Color.FromArgb(46,54,64);}
            widthButton.Text=tool==Tool.Mosaic?"颗粒 "+(8+strokeWidth*2):tool==Tool.Text?"字号 "+preferences.FontSize:"粗细 "+strokeWidth;
            widthButton.Visible=tool!=Tool.Select;
        }
        private void SetTool(Tool next)
        {
            if(textSizePicker!=null && textSizePicker.Visible && next!=Tool.Text)CloseTextSizePicker(true);
            selectedMark=null;
            tool = next;
            RefreshToolOptions();
            Cursor = tool == Tool.Text ? Cursors.IBeam : Cursors.Cross; Invalidate();
        }
        private bool HasSelection { get { return selection.Width >= 3 && selection.Height >= 3; } }
        protected override void WndProc(ref Message message)
        {
            if(textInput!=null && textInput.HandleBackground(ref message))return;
            base.WndProc(ref message);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics;
            g.DrawImageUnscaled(shot, 0, 0);
            using (Brush shade = new SolidBrush(Color.FromArgb(118, 7, 12, 18)))
            using (Region outside = new Region(ClientRectangle))
            { if (HasSelection) outside.Exclude(selection); g.FillRegion(shade, outside); }
            if (!HasSelection)
            {
                using (Brush b = new SolidBrush(Color.FromArgb(235, 30, 37, 46))) g.FillRectangle(b, hintArea);
                TextRenderer.DrawText(g, "拖动框选截图   ·   Alt+A   ·   Esc / 右键取消", Font, hintArea, Color.FromArgb(231, 239, 246), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            GraphicsState state = g.Save(); g.SetClip(selection);
            foreach (Mark m in VisibleMarks()) Drawing.DrawMark(g, shot, m);
            if (current != null) Drawing.DrawMark(g, shot, current);
            if(selectedMark!=null && textInput==null)
            {
                Rectangle bounds=Drawing.MarkBounds(selectedMark);bounds.Inflate(4,4);
                using(Pen outline=new Pen(accent,1)){outline.DashStyle=DashStyle.Dash;g.DrawRectangle(outline,bounds);}
                foreach(Point handle in AnnotationHandles())using(Brush brush=new SolidBrush(accent))g.FillRectangle(brush,handle.X-4,handle.Y-4,8,8);
            }
            if(tool==Tool.Text && textInput==null && selectedMark==null && (textSizePicker.Visible || !marks.Exists(m=>m.Tool==Tool.Text)))
            {
                Point at=selection.Contains(textPreviewPosition)?textPreviewPosition:new Point(selection.Left+Math.Min(12,selection.Width/4),selection.Top+Math.Min(12,selection.Height/4));
                DrawTextSample(g,at);
            }
            g.Restore(state);
            using (Pen border = new Pen(accent, 1)) g.DrawRectangle(border, selection.X, selection.Y, selection.Width - 1, selection.Height - 1);
            if (!dragging)
                foreach (Point p in Handles())
                { using (Brush b = new SolidBrush(Color.White)) g.FillRectangle(b, p.X - 3, p.Y - 3, 6, 6); using (Pen pen = new Pen(accent)) g.DrawRectangle(pen, p.X - 3, p.Y - 3, 6, 6); }
            string label = selection.Width + " × " + selection.Height;
            Size size = TextRenderer.MeasureText(label, labelFont);
            Rectangle badge = new Rectangle(Math.Max(0, selection.X), selection.Y > 28 ? selection.Y - 25 : selection.Y + 5, size.Width + 14, 22);
            using (Brush b = new SolidBrush(Color.FromArgb(30, 37, 46))) g.FillRectangle(b, badge);
            TextRenderer.DrawText(g, label, labelFont, badge, Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
        private Point[] Handles()
        {
            int x = selection.X, y = selection.Y, r = selection.Right - 1, b = selection.Bottom - 1, cx = (x + r) / 2, cy = (y + b) / 2;
            return new[] { new Point(x,y), new Point(cx,y), new Point(r,y), new Point(r,cy), new Point(r,b), new Point(cx,b), new Point(x,b), new Point(x,cy) };
        }
        private int HitHandle(Point p)
        {
            Point[] handles = Handles();
            for (int i = 0; i < handles.Length; i++) if (Math.Abs(p.X - handles[i].X) <= 7 && Math.Abs(p.Y - handles[i].Y) <= 7) return i;
            return -1;
        }
        private Point ClampPoint(Point p)
        { return new Point(Math.Max(0, Math.Min(shot.Width - 1, p.X)), Math.Max(0, Math.Min(shot.Height - 1, p.Y))); }
        private Point ClampToSelection(Point p)
        { return new Point(Math.Max(selection.Left, Math.Min(selection.Right - 1, p.X)), Math.Max(selection.Top, Math.Min(selection.Bottom - 1, p.Y))); }
        private IEnumerable<Mark> VisibleMarks(){foreach(Mark mark in marks)if(mark!=editingText)yield return mark;}
        private Mark FindMark(Point point){for(int i=marks.Count-1;i>=0;i--)if(Drawing.HitMark(marks[i],point))return marks[i];return null;}
        private void SelectMark(Mark mark)
        {
            selectedMark=mark;tool=mark.Tool;ink=mark.Color;strokeWidth=mark.Width;
            if(mark.Tool==Tool.Text)preferences.FontSize=TextSize.Clamp(mark.FontSize>0?mark.FontSize:19);
            RefreshToolOptions();Invalidate();
        }
        private Point[] AnnotationHandles()
        {
            if(selectedMark==null)return new Point[0];
            if(selectedMark.Tool==Tool.Arrow)return new[]{selectedMark.Start,selectedMark.End};
            if(selectedMark.Tool==Tool.Pen || selectedMark.Tool==Tool.Text)return new Point[0];
            Rectangle b=Drawing.MarkBounds(selectedMark);return new[]{b.Location,new Point(b.Right,b.Top),new Point(b.Right,b.Bottom),new Point(b.Left,b.Bottom)};
        }
        private int HitAnnotationHandle(Point point)
        {Point[] handles=AnnotationHandles();for(int i=0;i<handles.Length;i++)if(Math.Abs(point.X-handles[i].X)<=7 && Math.Abs(point.Y-handles[i].Y)<=7)return i;return -1;}
        private void OnCanvasDoubleClick(object sender,MouseEventArgs e)
        {
            if(e.Button!=MouseButtons.Left || !selection.Contains(e.Location) || current!=null)return;
            Mark hit=FindMark(e.Location);
            if(hit!=null){CommitText();SelectMark(hit);if(hit.Tool==Tool.Text)EditText(hit);}
            else Finish();
        }
        private void OnDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            if(e.Clicks>1)return;
            CloseTextSizePicker(true);
            CommitText(); start = ClampPoint(e.Location);rememberedDrag=false;
            if (!HasSelection)
            { creating = dragging = true; selection = new Rectangle(start, Size.Empty); bar.Hide(); Capture = true; return; }
            if(selection.Contains(start) && (tool==Tool.Select || selectedMark!=null))
            {
                int handle=HitAnnotationHandle(start);Mark hit=handle>=0?selectedMark:FindMark(start);
                if(hit!=null)
                {SelectMark(hit);annotationHandle=handle;annotationBounds=Drawing.MarkBounds(hit);annotationPoint=start;movingAnnotation=dragging=true;bar.Hide();Capture=true;return;}
            }
            selectedMark=null;RefreshToolOptions();
            if (tool == Tool.Select)
            {
                dragHandle = HitHandle(start); moving = dragHandle < 0 && selection.Contains(start);
                if (dragHandle >= 0 || moving) { originalSelection = selection; dragging = true; bar.Hide(); Capture = true; }
                return;
            }
            if (!selection.Contains(start)) return;
            if (tool == Tool.Text) {Mark hit=FindMark(start);if(hit!=null && hit.Tool==Tool.Text)EditText(hit);else BeginText(start);return; }
            current = new Mark { Tool = tool, Start = start, End = start, Color = ink, Width = strokeWidth };
            current.Points.Add(start); dragging = true; bar.Hide(); Capture = true;
        }
        private void OnMove(object sender, MouseEventArgs e)
        {
            Point point = ClampPoint(e.Location);
            if (!dragging)
            {
                if(tool==Tool.Text && textInput==null && selection.Contains(point)){textPreviewPosition=point;Invalidate();}
                if (tool == Tool.Select && HasSelection)
                {
                    int h = HitHandle(point);
                    Cursor = FindMark(point)!=null?Cursors.SizeAll:h == 0 || h == 4 ? Cursors.SizeNWSE : h == 2 || h == 6 ? Cursors.SizeNESW : h == 1 || h == 5 ? Cursors.SizeNS : h == 3 || h == 7 ? Cursors.SizeWE : selection.Contains(point) ? Cursors.SizeAll : Cursors.Cross;
                }
                return;
            }
            if(movingAnnotation && selectedMark!=null)
            {
                point=ClampToSelection(point);
                if(!rememberedDrag && point!=annotationPoint){RememberEdit();rememberedDrag=true;}
                if(annotationHandle>=0)
                {
                    if(selectedMark.Tool==Tool.Arrow){if(annotationHandle==0)selectedMark.Start=point;else selectedMark.End=point;}
                    else
                    {
                        int l=annotationBounds.Left,t=annotationBounds.Top,r=annotationBounds.Right,b=annotationBounds.Bottom;
                        if(annotationHandle==0 || annotationHandle==3)l=Math.Min(point.X,r-3);else r=Math.Max(point.X,l+3);
                        if(annotationHandle<2)t=Math.Min(point.Y,b-3);else b=Math.Max(point.Y,t+3);
                        selectedMark.Start=new Point(l,t);selectedMark.End=new Point(r,b);
                    }
                }
                else
                {
                    Rectangle bounds=Drawing.MarkBounds(selectedMark);int dx=point.X-annotationPoint.X,dy=point.Y-annotationPoint.Y;
                    if(bounds.Width<=selection.Width)dx=Math.Max(selection.Left-bounds.Left,Math.Min(selection.Right-bounds.Right,dx));
                    if(bounds.Height<=selection.Height)dy=Math.Max(selection.Top-bounds.Top,Math.Min(selection.Bottom-bounds.Bottom,dy));
                    selectedMark.Move(dx,dy);annotationPoint=point;
                }
            }
            else if (creating)
            {
                // Mouse coordinates name pixels; Rectangle.Right/Bottom are exclusive.
                selection = Drawing.Between(start, point);
                selection.Width++; selection.Height++;
            }
            else if (current != null)
            {
                point = ClampToSelection(point); current.End = point;
                Point last = current.Points[current.Points.Count - 1];
                if (Math.Abs(last.X - point.X) + Math.Abs(last.Y - point.Y) > 1) current.Points.Add(point);
            }
            else if (moving)
            {
                if(!rememberedDrag && point!=start){RememberEdit();rememberedDrag=true;}
                int x = Math.Max(0, Math.Min(shot.Width - originalSelection.Width, originalSelection.X + point.X - start.X));
                int y = Math.Max(0, Math.Min(shot.Height - originalSelection.Height, originalSelection.Y + point.Y - start.Y));
                int dx = x - selection.X, dy = y - selection.Y;
                selection.Location = new Point(x, y); foreach (Mark m in marks) m.Move(dx, dy);
            }
            else if (dragHandle >= 0)
            {
                if(!rememberedDrag && point!=start){RememberEdit();rememberedDrag=true;}
                int l = originalSelection.Left, t = originalSelection.Top, r = originalSelection.Right, b = originalSelection.Bottom;
                if (dragHandle == 0 || dragHandle == 6 || dragHandle == 7) l = Math.Min(point.X, r - 3);
                if (dragHandle == 2 || dragHandle == 3 || dragHandle == 4) r = Math.Max(point.X + 1, l + 3);
                if (dragHandle == 0 || dragHandle == 1 || dragHandle == 2) t = Math.Min(point.Y, b - 3);
                if (dragHandle == 4 || dragHandle == 5 || dragHandle == 6) b = Math.Max(point.Y + 1, t + 3);
                selection = Rectangle.FromLTRB(l, t, r, b);
            }
            Invalidate();
        }
        private void OnUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragging) return;
            OnMove(sender, e);
            EndDrag();
        }
        private void EndDrag()
        {
            if(!dragging)return;
            if (current != null) { if (current.Tool == Tool.Pen || current.Start != current.End){RememberEdit();marks.Add(current);} current = null; }
            dragging = creating = moving = movingAnnotation = false; dragHandle = annotationHandle = -1; Capture = false;
            if (!HasSelection) selection = Rectangle.Empty; else PlaceBar();
            Invalidate();
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            // Alt+Tab or a system dialog can consume MouseUp. Keep the last visible
            // geometry and release the gesture so the next mouse move cannot edit it.
            if(!Capture && !closing && !Disposing && !IsDisposed)EndDrag();
        }
        private void PlaceBar()
        {
            Point centerScreen = PointToScreen(new Point(selection.X + selection.Width / 2, selection.Y + selection.Height / 2));
            Rectangle monitor = Screen.FromPoint(centerScreen).Bounds; monitor.Offset(-Left, -Top);
            int x = Math.Max(monitor.Left + 4, Math.Min(selection.Right - bar.Width, monitor.Right - bar.Width - 4));
            int y = selection.Bottom + 10;
            if (y + bar.Height > monitor.Bottom - 4) y = selection.Top - bar.Height - 10;
            if (y < monitor.Top + 4) y = Math.Max(monitor.Top + 4, monitor.Bottom - bar.Height - 4);
            bar.Location = new Point(x, y); bar.Show(); bar.BringToFront();
        }
        private void BeginText(Point point)
        {
            textPosition = point;
            Rectangle area=TextEditorArea();
            using(Bitmap backdrop=Drawing.Render(shot,area,VisibleMarks()))textInput=new SceneTextBox(backdrop){Location=point,ForeColor=ink,
                Font = TextSize.CreateFont(preferences.FontSize)};
            textInput.TextChanged+=delegate{if(textInput!=null && textSizePicker.Visible)UpdateEditorBackdrop();};
            textInput.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; CommitText(); Focus(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CloseTextEditor(); Focus(); }
            };
            Controls.Add(textInput); textInput.BringToFront(); textInput.Focus();
        }
        private void EditText(Mark mark)
        {CommitText();SelectMark(mark);editingText=mark;BeginText(mark.Start);textInput.Text=mark.Text;textInput.SelectAll();Invalidate();}
        private Rectangle TextEditorArea()
        {
            return new Rectangle(textPosition,new Size(Math.Min(Math.Max(500,preferences.FontSize*8),selection.Right-textPosition.X),Math.Min(Math.Max(160,preferences.FontSize*3),selection.Bottom-textPosition.Y)));
        }
        private void DrawTextSample(Graphics graphics,Point at)
        {
            Drawing.DrawMark(graphics,shot,new Mark{Tool=Tool.Text,Start=at,End=at,Text="文字预览 Aa",FontSize=preferences.FontSize,Color=ink,Width=strokeWidth});
        }
        private void UpdateEditorBackdrop()
        {
            if(textInput==null)return;
            using(Bitmap backdrop=Drawing.Render(shot,TextEditorArea(),VisibleMarks()))
            {
                // Placeholder pixels live only in the editor background, never in its Text or committed marks.
                if(textSizePicker.Visible && String.IsNullOrWhiteSpace(textInput.Text))using(Graphics graphics=Graphics.FromImage(backdrop))DrawTextSample(graphics,Point.Empty);
                textInput.SetBackdrop(backdrop);
            }
        }
        private void CommitText()
        {
            if (textInput == null) return;
            if (!String.IsNullOrWhiteSpace(textInput.Text))
            {
                Mark mark=editingText??new Mark{Tool=Tool.Text,Start=textPosition,End=textPosition};
                if(editingText==null || mark.Text!=textInput.Text || mark.Color!=ink || mark.Width!=strokeWidth || mark.FontSize!=preferences.FontSize)RememberEdit();
                mark.Text=textInput.Text;mark.Color=ink;mark.Width=strokeWidth;mark.FontSize=preferences.FontSize;
                if(editingText==null)marks.Add(mark);
            }
            else if(editingText!=null){RememberEdit();marks.Remove(editingText);selectedMark=null;}
            CloseTextEditor();
        }
        private void CloseTextEditor()
        {
            if(textInput==null)return;
            SceneTextBox previous = textInput; textInput = null; Controls.Remove(previous); Font font = previous.Font; previous.Dispose(); font.Dispose(); Invalidate();
            editingText=null;if(selectedMark!=null)SelectMark(selectedMark);else RefreshToolOptions();
        }
        private void OnKeys(object sender, KeyEventArgs e)
        {
            if(textSizePicker.Visible)
            {
                if(e.KeyCode==Keys.Escape){CloseTextSizePicker(false);e.SuppressKeyPress=true;}
                else if(e.KeyCode==Keys.Enter){CloseTextSizePicker(true);e.SuppressKeyPress=true;}
                return;
            }
            if (textInput != null) return;
            if (e.KeyCode == Keys.Escape) { if(selectedMark!=null){selectedMark=null;RefreshToolOptions();Invalidate();}else Close(); e.SuppressKeyPress = true; }
            else if(e.KeyCode==Keys.Delete && selectedMark!=null){RememberEdit();marks.Remove(selectedMark);selectedMark=null;RefreshToolOptions();Invalidate();e.SuppressKeyPress=true;}
            else if (e.KeyCode == Keys.Enter || (e.Control && e.KeyCode == Keys.C)) { Finish(); e.SuppressKeyPress = true; }
            else if (e.Control && e.KeyCode == Keys.S) { Save(); e.SuppressKeyPress = true; }
            else if (e.Control && e.KeyCode == Keys.Z) { Undo(); e.SuppressKeyPress = true; }
        }
        private void RememberEdit()
        {
            List<Mark> copy=new List<Mark>();foreach(Mark mark in marks)copy.Add(mark.Clone());
            undo.Add(new EditSnapshot{Selection=selection,Marks=copy});if(undo.Count>100)undo.RemoveAt(0);
        }
        private void Undo()
        {
            EndDrag();CommitText();if(undo.Count==0)return;EditSnapshot previous=undo[undo.Count-1];undo.RemoveAt(undo.Count-1);
            selection=previous.Selection;marks.Clear();marks.AddRange(previous.Marks);selectedMark=null;
            if(HasSelection)PlaceBar();else bar.Hide();RefreshToolOptions();Invalidate();
        }
        private void ResetSelection() { EndDrag();CommitText();RememberEdit();marks.Clear();selectedMark=null;selection = Rectangle.Empty; bar.Hide(); SetTool(Tool.Select); Focus(); }
        private void Finish()
        {
            if (!HasSelection || closing) return; EndDrag();CloseTextSizePicker(true);CommitText();
            try
            {
                bool archived;
                using (Bitmap result = BuildResult())
                    archived=ExportResult(result,archive,CopyToClipboard);
                closing = true; Close(); notify("截图已复制，可直接 Ctrl+V 粘贴。"+(archived?"":"\n历史归档失败，请及时粘贴或保存副本。")); Program.Log("copied capture to clipboard");
            }
            catch (Exception e) { MessageBox.Show(this, "复制失败，截图仍保留，可重试或保存。\n" + e.Message, "轻截图"); }
        }
        private void StartAi(bool translate)
        {
            if (!HasSelection || closing || aiAction == null) return;
            EndDrag(); CloseTextSizePicker(true); CommitText();
            try
            {
                using (Bitmap result = BuildResult())
                {
                    try { archive(result); }
                    catch (Exception e) { Program.Log("AI screenshot archive failed: " + e.GetType().Name); notify("历史归档未完成，本次截图仍可在 AI 窗口中处理。"); }
                    Bitmap snapshot = new Bitmap(result);
                    try { aiAction(snapshot, translate); } catch { snapshot.Dispose(); throw; }
                }
                closing = true; Close();
            }
            catch (Exception) { MessageBox.Show(this, "AI 窗口未能打开，截图仍保留，请重试。", "轻截图"); }
        }
        private void Save()
        {
            if (!HasSelection || closing) return; EndDrag();CloseTextSizePicker(true);CommitText();
            using (SaveFileDialog dialog = new SaveFileDialog { Filter = "PNG 图片|*.png", FileName = "截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), AddExtension = true, OverwritePrompt = true })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { bool archived;using (Bitmap result = BuildResult()) archived=ExportResult(result,archive,delegate(Bitmap image){image.Save(dialog.FileName,ImageFormat.Png);}); closing = true; Close(); notify("截图已保存。"+(archived?"":"\n历史归档失败，另存的 PNG 不受影响。")); Program.Log("saved PNG capture"); }
                catch (Exception e) { MessageBox.Show(this, "保存失败：" + e.Message, "轻截图"); }
            }
        }
        internal static bool ExportResult(Bitmap image,Action<Bitmap> archiveImage,Action<Bitmap> writeOutput)
        {
            bool archived=true;
            try{archiveImage(image);}
            catch(Exception error){archived=false;Program.Log("capture archive failed: "+error);}
            // History is best effort. A full or unavailable history folder must not
            // prevent copying or saving elsewhere; output errors still keep the editor open.
            writeOutput(image);return archived;
        }
        private static void CopyToClipboard(Bitmap image)
        {
            using(MemoryStream png=new MemoryStream())
            {
                image.Save(png,ImageFormat.Png);png.Position=0;
                DataObject data=new DataObject();data.SetData(DataFormats.Bitmap,true,image);data.SetData("PNG",false,png);
                Clipboard.SetDataObject(data,true,6,80);
            }
        }
        internal Bitmap BuildResult(){return Drawing.Render(shot,selection,marks);}
        protected override void Dispose(bool disposing)
        {
            if (disposing) { shot.Dispose(); tips.Dispose(); labelFont.Dispose(); if (textInput != null) textInput.Font.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
