namespace Private_universalis_v1
{
    partial class Main_Window
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.rtbMessages = new System.Windows.Forms.RichTextBox();
            this.btnConnect = new System.Windows.Forms.Button();
            this.btnDisconnect = new System.Windows.Forms.Button();
            this.Items_Grid = new System.Windows.Forms.DataGridView();
            this.Listings_Grid = new System.Windows.Forms.DataGridView();
            this.Sales_Grid = new System.Windows.Forms.DataGridView();
            this.Enable_live_update_button = new System.Windows.Forms.Button();
            this.Sales_Count_box = new System.Windows.Forms.TextBox();
            this.Listings_Count_box = new System.Windows.Forms.TextBox();
            this.Items_Count_box = new System.Windows.Forms.TextBox();
            this.Item_Name_dropdown_box = new System.Windows.Forms.ComboBox();
            this.Item_Name_input_box = new System.Windows.Forms.TextBox();
            ((System.ComponentModel.ISupportInitialize)(this.Items_Grid)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.Listings_Grid)).BeginInit();
            ((System.ComponentModel.ISupportInitialize)(this.Sales_Grid)).BeginInit();
            this.SuspendLayout();
            // 
            // rtbMessages
            // 
            this.rtbMessages.Location = new System.Drawing.Point(1586, 356);
            this.rtbMessages.MaxLength = 5000;
            this.rtbMessages.Name = "rtbMessages";
            this.rtbMessages.Size = new System.Drawing.Size(182, 715);
            this.rtbMessages.TabIndex = 0;
            this.rtbMessages.Text = "";
            // 
            // btnConnect
            // 
            this.btnConnect.Location = new System.Drawing.Point(12, 10);
            this.btnConnect.Name = "btnConnect";
            this.btnConnect.Size = new System.Drawing.Size(104, 23);
            this.btnConnect.TabIndex = 1;
            this.btnConnect.Text = "Connect";
            this.btnConnect.UseVisualStyleBackColor = true;
            this.btnConnect.Click += new System.EventHandler(this.Button_connect_click);
            // 
            // btnDisconnect
            // 
            this.btnDisconnect.Location = new System.Drawing.Point(122, 10);
            this.btnDisconnect.Name = "btnDisconnect";
            this.btnDisconnect.Size = new System.Drawing.Size(99, 23);
            this.btnDisconnect.TabIndex = 2;
            this.btnDisconnect.Text = "Disconnect";
            this.btnDisconnect.UseVisualStyleBackColor = true;
            this.btnDisconnect.Click += new System.EventHandler(this.Button_disconnect_click);
            // 
            // Items_Grid
            // 
            this.Items_Grid.AllowUserToAddRows = false;
            this.Items_Grid.AllowUserToDeleteRows = false;
            this.Items_Grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.Items_Grid.Location = new System.Drawing.Point(12, 356);
            this.Items_Grid.Name = "Items_Grid";
            this.Items_Grid.RowHeadersVisible = false;
            this.Items_Grid.RowHeadersWidthSizeMode = System.Windows.Forms.DataGridViewRowHeadersWidthSizeMode.DisableResizing;
            this.Items_Grid.Size = new System.Drawing.Size(607, 715);
            this.Items_Grid.TabIndex = 3;
            this.Items_Grid.CellContentClick += new System.Windows.Forms.DataGridViewCellEventHandler(this.Items_Grid_CellContentClick);
            // 
            // Listings_Grid
            // 
            this.Listings_Grid.AllowUserToAddRows = false;
            this.Listings_Grid.AllowUserToDeleteRows = false;
            this.Listings_Grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.Listings_Grid.Location = new System.Drawing.Point(625, 356);
            this.Listings_Grid.Name = "Listings_Grid";
            this.Listings_Grid.RowHeadersVisible = false;
            this.Listings_Grid.Size = new System.Drawing.Size(493, 715);
            this.Listings_Grid.TabIndex = 4;
            // 
            // Sales_Grid
            // 
            this.Sales_Grid.AllowUserToAddRows = false;
            this.Sales_Grid.AllowUserToDeleteRows = false;
            this.Sales_Grid.ColumnHeadersHeightSizeMode = System.Windows.Forms.DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.Sales_Grid.Location = new System.Drawing.Point(1124, 356);
            this.Sales_Grid.Name = "Sales_Grid";
            this.Sales_Grid.RowHeadersVisible = false;
            this.Sales_Grid.Size = new System.Drawing.Size(456, 715);
            this.Sales_Grid.TabIndex = 5;
            // 
            // Enable_live_update_button
            // 
            this.Enable_live_update_button.Location = new System.Drawing.Point(12, 39);
            this.Enable_live_update_button.Name = "Enable_live_update_button";
            this.Enable_live_update_button.Size = new System.Drawing.Size(209, 23);
            this.Enable_live_update_button.TabIndex = 6;
            this.Enable_live_update_button.Text = "Update Live";
            this.Enable_live_update_button.UseVisualStyleBackColor = true;
            this.Enable_live_update_button.Click += new System.EventHandler(this.Enable_live_update_button_Click);
            // 
            // Sales_Count_box
            // 
            this.Sales_Count_box.Location = new System.Drawing.Point(12, 330);
            this.Sales_Count_box.Name = "Sales_Count_box";
            this.Sales_Count_box.Size = new System.Drawing.Size(156, 20);
            this.Sales_Count_box.TabIndex = 7;
            // 
            // Listings_Count_box
            // 
            this.Listings_Count_box.Location = new System.Drawing.Point(12, 304);
            this.Listings_Count_box.Name = "Listings_Count_box";
            this.Listings_Count_box.Size = new System.Drawing.Size(156, 20);
            this.Listings_Count_box.TabIndex = 8;
            // 
            // Items_Count_box
            // 
            this.Items_Count_box.Location = new System.Drawing.Point(12, 278);
            this.Items_Count_box.Name = "Items_Count_box";
            this.Items_Count_box.Size = new System.Drawing.Size(156, 20);
            this.Items_Count_box.TabIndex = 9;
            // 
            // Item_Name_dropdown_box
            // 
            this.Item_Name_dropdown_box.FormattingEnabled = true;
            this.Item_Name_dropdown_box.Location = new System.Drawing.Point(12, 94);
            this.Item_Name_dropdown_box.Name = "Item_Name_dropdown_box";
            this.Item_Name_dropdown_box.Size = new System.Drawing.Size(209, 21);
            this.Item_Name_dropdown_box.TabIndex = 10;
            this.Item_Name_dropdown_box.SelectedIndexChanged += new System.EventHandler(this.Item_Name_dropdown_box_SelectedIndexChanged);
            // 
            // Item_Name_input_box
            // 
            this.Item_Name_input_box.Location = new System.Drawing.Point(12, 68);
            this.Item_Name_input_box.Name = "Item_Name_input_box";
            this.Item_Name_input_box.Size = new System.Drawing.Size(209, 20);
            this.Item_Name_input_box.TabIndex = 11;
            this.Item_Name_input_box.TextChanged += new System.EventHandler(this.Item_Name_input_box_TextChanged);
            this.Item_Name_input_box.KeyDown += new System.Windows.Forms.KeyEventHandler(this.Item_Name_input_box_KeyDown);
            // 
            // Main_Window
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(1780, 1083);
            this.Controls.Add(this.Item_Name_input_box);
            this.Controls.Add(this.Item_Name_dropdown_box);
            this.Controls.Add(this.Items_Count_box);
            this.Controls.Add(this.Listings_Count_box);
            this.Controls.Add(this.Sales_Count_box);
            this.Controls.Add(this.Enable_live_update_button);
            this.Controls.Add(this.Sales_Grid);
            this.Controls.Add(this.Listings_Grid);
            this.Controls.Add(this.Items_Grid);
            this.Controls.Add(this.btnDisconnect);
            this.Controls.Add(this.btnConnect);
            this.Controls.Add(this.rtbMessages);
            this.Name = "Main_Window";
            this.Text = "Form1";
            ((System.ComponentModel.ISupportInitialize)(this.Items_Grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.Listings_Grid)).EndInit();
            ((System.ComponentModel.ISupportInitialize)(this.Sales_Grid)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.RichTextBox rtbMessages;
        private System.Windows.Forms.Button btnConnect;
        private System.Windows.Forms.Button btnDisconnect;
        private System.Windows.Forms.DataGridView Items_Grid;
        private System.Windows.Forms.DataGridView Listings_Grid;
        private System.Windows.Forms.DataGridView Sales_Grid;
        private System.Windows.Forms.Button Enable_live_update_button;
        private System.Windows.Forms.TextBox Sales_Count_box;
        private System.Windows.Forms.TextBox Listings_Count_box;
        private System.Windows.Forms.TextBox Items_Count_box;
        private System.Windows.Forms.ComboBox Item_Name_dropdown_box;
        private System.Windows.Forms.TextBox Item_Name_input_box;
    }
}

