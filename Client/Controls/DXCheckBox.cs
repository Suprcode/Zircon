using Library;
using System;
using System.Drawing;
using System.Windows.Forms;

//Cleaned
namespace Client.Controls
{
    public sealed class DXCheckBox : DXControl
    {
        #region Properites

        #region Checked

        public bool Checked
        {
            get => _Checked;
            set
            {
                if (_Checked == value) return;

                bool oldValue = _Checked;
                _Checked = value;

                OnCheckedChanged(oldValue, value);
            }
        }
        private bool _Checked;
        public event EventHandler<EventArgs> CheckedChanged;
        public void OnCheckedChanged(bool oValue, bool nValue)
        {
            CheckedChanged?.Invoke(this, EventArgs.Empty);

            Box.Index = Checked ? 162 : 161;
        }

        #endregion

        #region ReadOnly

        public bool ReadOnly
        {
            get => _ReadOnly;
            set
            {
                if (_ReadOnly == value) return;

                bool oldValue = _ReadOnly;
                _ReadOnly = value;

                OnReadOnlyChanged(oldValue, value);
            }
        }
        private bool _ReadOnly;
        public event EventHandler<EventArgs> ReadOnlyChanged;
        public void OnReadOnlyChanged(bool oValue, bool nValue)
        {
            ReadOnlyChanged?.Invoke(this, EventArgs.Empty);
        }

        #endregion

        public DXLabel Label { get; private set; }
        public DXImageControl Box { get; private set; }

        private int? rightEdge;

        public int LabelBoxPadding
        {
            get => _LabelBoxPadding;
            set
            {
                if (_LabelBoxPadding == value) return;

                int oldValue = _LabelBoxPadding;
                _LabelBoxPadding = value;

                OnLabelBoxPaddingChanged(oldValue, value);
            }
        }
        private int _LabelBoxPadding = 2;
        public event EventHandler<EventArgs> LabelBoxPaddingChanged;
        public void OnLabelBoxPaddingChanged(int oValue, int nValue)
        {
            LabelBoxPaddingChanged?.Invoke(this, EventArgs.Empty);

            UpdateControl();
        }

        #endregion

        public DXCheckBox()
        {
            Label = new DXLabel
            {
                Parent = this,
                IsControl = false,
                AlignRight = true
            };

            Box = new DXImageControl
            {
                Index = 161,
                LibraryFile = LibraryFile.GameInter,
                Parent = this,
                IsControl = false,
            };
            Label.SizeChanged += (o, e) => UpdateControl();
            Box.IndexChanged += (o, e) => UpdateControl();
            UpdateControl();
        }

        #region Methods

        public void SetRightAlignedLocation(int right, int y)
        {
            // Label measurements can change after layout when the UI scale changes.
            rightEdge = right;
            Location = new Point(right - Size.Width, y);
        }

        private void UpdateControl()
        {
            int boxX = Label.Size.Width == 0 ? 0 : Label.Size.Width + LabelBoxPadding;
            Box.Location = new Point(boxX, 1);
            Size = new Size(boxX + Box.Size.Width, Math.Max(Label.Size.Height, Box.Location.Y + Box.Size.Height));

            if (rightEdge.HasValue)
                Location = new Point(rightEdge.Value - Size.Width, Location.Y);
        }

        public override void OnMouseClick(MouseEventArgs e)
        {
            if (!IsEnabled) return;

            base.OnMouseClick(e);

            if (ReadOnly) return;

            Checked = !Checked;
        }

        public void SetSilentState(bool check)
        {
            _Checked = check;
            Box.Index = Checked ? 162 : 161;
        }

        #endregion

        #region IDisposable
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                if (Label != null)
                {
                    if (!Label.IsDisposed)
                        Label.Dispose();
                    Label = null;
                }

                if (Box != null)
                {
                    if (!Box.IsDisposed)
                        Box.Dispose();
                    Box = null;
                }

                _Checked = false;
                CheckedChanged = null;

                _ReadOnly = false;
                ReadOnlyChanged = null;
            }
        }
        #endregion
    }
}
