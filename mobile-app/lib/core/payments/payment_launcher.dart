import 'package:flutter/material.dart';
import '../../app/i18n.dart';
import '../../app/theme.dart';
import '../models/mobile_models.dart';

/// Result returned from a Cashfree or Sandbox/Mock checkout session.
class PaymentCheckoutResult {
  const PaymentCheckoutResult({
    required this.success,
    this.gatewayPaymentId,
    this.signature,
    this.errorMessage,
    this.cancelled = false,
  });

  final bool success;
  final String? gatewayPaymentId;
  final String? signature;
  final String? errorMessage;
  final bool cancelled;
}

class PaymentOrderSession {
  const PaymentOrderSession({
    required this.paymentId,
    required this.gatewayOrderId,
    required this.keyId,
    required this.amountMinor,
    required this.currencyCode,
    required this.provider,
  });

  final String paymentId;
  final String gatewayOrderId;
  final String keyId;
  final int amountMinor;
  final String currencyCode;
  final String provider;

  factory PaymentOrderSession.fromJson(Map<String, dynamic> json) => PaymentOrderSession(
        paymentId: json['paymentId'] as String,
        gatewayOrderId: json['gatewayOrderId'] as String,
        keyId: json['keyId'] as String? ?? '',
        amountMinor: (json['amountMinor'] as num?)?.toInt() ?? 0,
        currencyCode: json['currencyCode'] as String? ?? 'INR',
        provider: json['provider'] as String? ?? 'Cashfree',
      );
}

/// Clean gateway-agnostic checkout interface.
/// Primary target gateway selected for ClassDesk: **Cashfree** (`flutter_cashfree_pg_sdk`).
///
/// Swap-in guide for live Cashfree Production / Sandbox:
/// 1. Add `flutter_cashfree_pg_sdk` to `pubspec.yaml` and configure backend
///    `Payments:Provider = "Cashfree"` returning `paymentSessionId`.
/// 2. Implement `CashfreePaymentLauncher.openCheckout` using
///    `CFSessionBuilder` + `CFDropCheckoutPaymentBuilder` + `CFPaymentGatewayService`.
/// 3. Never trust payment success from the device alone — always confirm via
///    the backend verify/status endpoint and Cashfree webhook!
abstract class PaymentLauncher {
  Future<PaymentCheckoutResult> openCheckout({
    required BuildContext context,
    required PaymentOrderSession order,
    required String customerName,
    String? customerEmail,
    String? customerPhone,
  });
}

/// Cashfree-branded Sandbox/Mock checkout sheet for local development before
/// live Cashfree merchant credentials are activated.
class CashfreeSandboxLauncher implements PaymentLauncher {
  const CashfreeSandboxLauncher();

  @override
  Future<PaymentCheckoutResult> openCheckout({
    required BuildContext context,
    required PaymentOrderSession order,
    required String customerName,
    String? customerEmail,
    String? customerPhone,
  }) async {
    final confirmed = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      showDragHandle: true,
      builder: (ctx) => _CashfreeCheckoutSheet(
        order: order,
        customerName: customerName,
        customerEmail: customerEmail,
      ),
    );

    if (confirmed != true) {
      return const PaymentCheckoutResult(success: false, cancelled: true);
    }

    // In live Cashfree mode, SDK callbacks return control to the server status
    // verifier. In Mock/Sandbox dev mode, backend verifies order via HMAC.
    return PaymentCheckoutResult(
      success: true,
      gatewayPaymentId: 'cf_sim_${DateTime.now().millisecondsSinceEpoch}',
      signature: 'SANDBOX_SIMULATED_SIGNATURE',
    );
  }
}

class _CashfreeCheckoutSheet extends StatelessWidget {
  const _CashfreeCheckoutSheet({
    required this.order,
    required this.customerName,
    this.customerEmail,
  });

  final PaymentOrderSession order;
  final String customerName;
  final String? customerEmail;

  @override
  Widget build(BuildContext context) {
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.fromLTRB(20, 4, 20, 20),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(
                    gradient: ClassDeskColors.brandGradient,
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: const Icon(Icons.lock_rounded, color: Colors.white),
                ),
                const SizedBox(width: 12),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(context.tr('Cashfree Checkout'), style: Theme.of(context).textTheme.titleLarge),
                      Text(
                        context.tr('Sandbox Mode · Server-Calculated Amount'),
                        style: Theme.of(context).textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 18),
            Card(
              child: Padding(
                padding: const EdgeInsets.all(16),
                child: Column(
                  children: [
                    _Row(context.tr('Order ID'), order.gatewayOrderId),
                    const SizedBox(height: 8),
                    _Row(context.tr('Payer'), customerName),
                    if (customerEmail != null && customerEmail!.isNotEmpty) ...[
                      const SizedBox(height: 8),
                      _Row(context.tr('Email'), customerEmail!),
                    ],
                    const SizedBox(height: 12),
                    const Divider(),
                    const SizedBox(height: 12),
                    Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        Text(context.tr('Total Payable'), style: const TextStyle(fontWeight: FontWeight.w700)),
                        Text(
                          MoneyFormat.formatPaise(order.amountMinor),
                          style: Theme.of(context).textTheme.headlineSmall?.copyWith(
                                color: ClassDeskColors.indigoLight,
                              ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(height: 12),
            Text(
              context.tr(
                'Supports UPI (GPay, PhonePe, Paytm), Cards, and Net Banking once live Cashfree keys are configured.',
              ),
              style: Theme.of(context).textTheme.bodySmall,
              textAlign: TextAlign.center,
            ),
            const SizedBox(height: 18),
            FilledButton.icon(
              onPressed: () => Navigator.of(context).pop(true),
              icon: const Icon(Icons.verified_user_rounded),
              label: Text(context.tr('Pay {amount} (Test)', {'amount': MoneyFormat.formatPaise(order.amountMinor)})),
            ),
            const SizedBox(height: 8),
            OutlinedButton(
              onPressed: () => Navigator.of(context).pop(false),
              child: Text(context.tr('Cancel')),
            ),
          ],
        ),
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row(this.label, this.value);

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Text(label, style: Theme.of(context).textTheme.bodySmall),
        Flexible(
          child: Text(
            value,
            overflow: TextOverflow.ellipsis,
            style: const TextStyle(fontWeight: FontWeight.w600, fontSize: 13),
          ),
        ),
      ],
    );
  }
}
