# O leitor de QR code do Google cria estas classes pelo nome. A regra que vem com ele não cita o construtor, e o R8
# deste AGP só o mantém se for pedido; sem ele, o app fecha ao tocar em "Ler QR code" (só na versão release).
-keep class * implements com.google.firebase.components.ComponentRegistrar { <init>(); }
