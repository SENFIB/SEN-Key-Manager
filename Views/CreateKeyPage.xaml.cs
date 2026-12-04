<UserControl x:Class="SenKeyManager.Views.CreateKeyPage"
             xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
    <StackPanel>
        <TextBlock Style="{StaticResource PageTitle}" Text="ساخت کلید جدید"/>
        <TextBlock Style="{StaticResource PageSubtitle}" Text="یک Keystore استاندارد اندروید بسازید؛ سازگار با Gradle و apksigner"/>

        <Border x:Name="ReadOnlyAlert" Style="{StaticResource AlertDanger}" Margin="0,0,0,14" Visibility="Collapsed">
            <TextBlock TextWrapping="Wrap" Foreground="{DynamicResource TextBrush}"
                       Text="برنامه در حالت فقط‌خواندنی است (فایل ذخیره خوانده نشد)؛ ساخت کلید جدید فعلاً غیرفعال است."/>
        </Border>

        <Border Style="{StaticResource AlertWarning}" Margin="0,0,0,16">
            <TextBlock TextWrapping="Wrap" LineHeight="22" Foreground="{DynamicResource TextBrush}"
                       Text="رمزها را جایی امن یادداشت کنید و بعد از ساخت کلید حتماً پشتیبان بگیرید. بدون کلید و رمز آن، امکان به‌روزرسانی برنامه با همان امضا وجود ندارد."/>
        </Border>

        <Border Style="{StaticResource Card}" Padding="22" Margin="0,0,0,16">
            <StackPanel>
                <TextBlock Style="{StaticResource SectionTitle}" Text="مشخصات کلید"/>
                <Grid Margin="0,14,0,0">
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="18"/>
                        <ColumnDefinition Width="*"/>
                    </Grid.ColumnDefinitions>
                    <Grid.RowDefinitions>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="Auto"/>
                        <RowDefinition Height="Auto"/>
                    </Grid.RowDefinitions>

                    <StackPanel Grid.Row="0" Grid.Column="0" Margin="0,0,0,16">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="نام پروژه"/>
                        <TextBox x:Name="ProjectNameBox" MaxLength="80"/>
                        <TextBlock Style="{StaticResource MutedText}" Margin="0,4,0,0" TextWrapping="Wrap"
                                   Text="فقط برای شناخت خودتان؛ مثلاً «اپ فروشگاه». بعداً قابل تغییر است."/>
                    </StackPanel>

                    <StackPanel Grid.Row="0" Grid.Column="2" Margin="0,0,0,16">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="Alias (نام مستعار کلید)"/>
                        <TextBox x:Name="AliasBox" Style="{StaticResource LtrTextBox}" MaxLength="63" Text="upload"/>
                        <TextBlock Style="{StaticResource MutedText}" Margin="0,4,0,0" TextWrapping="Wrap"
                                   Text="فقط حروف انگلیسی، عدد و - _ . ؛ بعد از ساخت قابل تغییر نیست."/>
                    </StackPanel>

                    <StackPanel Grid.Row="1" Grid.Column="0" Margin="0,0,0,16">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="رمز Keystore (Store Password)"/>
                        <PasswordBox x:Name="StorePwBox"/>
                        <TextBlock Style="{StaticResource MutedText}" Margin="0,4,0,0" TextWrapping="Wrap"
                                   Text="حداقل ۶ نویسه، فقط حروف انگلیسی/عدد/نمادها، بدون فاصله و بدون حروف فارسی."/>
                    </StackPanel>

                    <StackPanel Grid.Row="1" Grid.Column="2" Margin="0,0,0,16">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="تکرار رمز Keystore"/>
                        <PasswordBox x:Name="StorePwConfirmBox"/>
                    </StackPanel>

                    <StackPanel Grid.Row="2" Grid.Column="0" Margin="0,0,0,4">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="رمز کلید (Key Password) — اختیاری"/>
                        <PasswordBox x:Name="KeyPwBox"/>
                        <TextBlock Style="{StaticResource MutedText}" Margin="0,4,0,0" TextWrapping="Wrap"
                                   Text="اگر خالی بماند، همان رمز Keystore استفاده می‌شود. در فرمت PKCS#12 این دو رمز باید یکی باشند."/>
                    </StackPanel>

                    <StackPanel Grid.Row="2" Grid.Column="2" VerticalAlignment="Top" Margin="0,24,0,0">
                        <Button Content="ساخت رمز قوی و تصادفی" Click="GeneratePassword_Click" HorizontalAlignment="Right"/>
                    </StackPanel>
                </Grid>
            </StackPanel>
        </Border>

        <Border Style="{StaticResource Card}" Padding="22" Margin="0,0,0,16">
            <StackPanel>
                <TextBlock Style="{StaticResource SectionTitle}" Text="اطلاعات گواهی (اختیاری)"/>
                <TextBlock Style="{StaticResource MutedText}" Margin="0,4,0,12" TextWrapping="Wrap"
                           Text="اگر خالی بگذارید، برنامه مقدار پیش‌فرض مناسب می‌گذارد. این اطلاعات فقط در گواهی داخل کلید ثبت می‌شود."/>
                <Grid>
                    <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="18"/>
                        <ColumnDefinition Width="*"/>
                        <ColumnDefinition Width="18"/>
                        <ColumnDefinition Width="120"/>
                    </Grid.ColumnDefinitions>
                    <StackPanel Grid.Column="0">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="نام (CN)"/>
                        <TextBox x:Name="CnBox" Style="{StaticResource LtrTextBox}" MaxLength="64"/>
                    </StackPanel>
                    <StackPanel Grid.Column="2">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="سازمان (O)"/>
                        <TextBox x:Name="OrgBox" Style="{StaticResource LtrTextBox}" MaxLength="64"/>
                    </StackPanel>
                    <StackPanel Grid.Column="4">
                        <TextBlock Style="{StaticResource FieldLabel}" Text="کد کشور"/>
                        <TextBox x:Name="CountryBox" Style="{StaticResource LtrTextBox}" MaxLength="2"/>
                    </StackPanel>
                </Grid>
            </StackPanel>
        </Border>

        <Border Style="{StaticResource Card}" Padding="22" Margin="0,0,0,16">
            <StackPanel>
                <TextBlock Style="{StaticResource SectionTitle}" Text="مشخصات فنی (ثابت)"/>
                <WrapPanel Margin="-4,10,0,0">
                    <Border Style="{StaticResource Badge}" Margin="4"><TextBlock Text="RSA 2048" Foreground="{DynamicResource AccentBrush}"/></Border>
                    <Border Style="{StaticResource Badge}" Margin="4"><TextBlock Text="اعتبار ۱۰٬۰۰۰ روز" Foreground="{DynamicResource AccentBrush}"/></Border>
                    <Border Style="{StaticResource Badge}" Margin="4"><TextBlock Text="فرمت PKCS#12" Foreground="{DynamicResource AccentBrush}"/></Border>
                    <Border Style="{StaticResource Badge}" Margin="4"><TextBlock Text="امضای SHA-256" Foreground="{DynamicResource AccentBrush}"/></Border>
                </WrapPanel>
                <TextBlock Style="{StaticResource MutedText}" Margin="0,10,0,0" TextWrapping="Wrap"
                           Text="قبل از ذخیره، برنامه کلید ساخته‌شده را دوباره می‌خواند و کامل بررسی می‌کند. اگر بررسی ناموفق باشد، چیزی ذخیره نمی‌شود. کلید موجود هرگز بی‌صدا جایگزین نمی‌شود."/>
            </StackPanel>
        </Border>

        <WrapPanel Margin="-4,0,0,0">
            <Button x:Name="CreateButton" Style="{StaticResource PrimaryButton}" Content="ساخت و ذخیرهٔ کلید"
                    Margin="4" Click="Create_Click"/>
            <Button Style="{StaticResource GhostButton}" Content="پاک کردن فرم" Margin="4" Click="Clear_Click"/>
        </WrapPanel>
    </StackPanel>
</UserControl>
