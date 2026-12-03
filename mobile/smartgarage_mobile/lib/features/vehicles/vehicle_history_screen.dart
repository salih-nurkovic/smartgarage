import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/formatting.dart';
import '../../core/providers.dart';
import '../../core/theme.dart';
import '../../core/widgets/common.dart';
import '../../core/widgets/paged_list.dart';
import '../../data/models/appointment.dart';
import '../../data/models/payment.dart';
import '../../data/models/vehicle.dart';
import '../appointments/appointment_card.dart';
import '../payments/payments_screen.dart';

/// Everything recorded for one vehicle: its appointments, the services done on it and what was
/// paid for them. The lists are filtered on the server by the vehicle.
class VehicleHistoryScreen extends ConsumerWidget {
  const VehicleHistoryScreen({required this.vehicleId, super.key});

  final int vehicleId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final vehicle = ref.watch(vehiclesProvider).value?.where((v) => v.id == vehicleId).firstOrNull;
    final appointments = ref.watch(appointmentRepositoryProvider);
    final payments = ref.watch(paymentRepositoryProvider);
    final version = ref.watch(appointmentsVersionProvider);
    final money = ref.watch(moneyProvider);

    return DefaultTabController(
      length: 3,
      child: Scaffold(
        appBar: AppBar(
          title: Text(vehicle == null ? 'Historija vozila' : vehicle.displayName),
          bottom: const TabBar(
            tabs: [Tab(text: 'Rezervacije'), Tab(text: 'Servisi'), Tab(text: 'Uplate')],
          ),
        ),
        body: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (vehicle != null) _Summary(vehicle: vehicle),
            Expanded(
              child: TabBarView(
                children: [
                  PagedList<AppointmentListItem>(
                    reloadKey: version,
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                    fetch: (page) => appointments.list(vehicleId: vehicleId, page: page),
                    empty: const EmptyView(
                      icon: Icons.event_busy_outlined,
                      message: 'Za ovo vozilo još nema rezervacija.',
                    ),
                    itemBuilder: (context, item, _) => AppointmentCard(item: item, money: money),
                  ),
                  PagedList<AppointmentListItem>(
                    reloadKey: version,
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                    fetch: (page) =>
                        appointments.list(vehicleId: vehicleId, status: AppointmentStatus.completed, page: page),
                    empty: const EmptyView(
                      icon: Icons.build_circle_outlined,
                      message: 'Na ovom vozilu još nije završen nijedan servis.',
                    ),
                    itemBuilder: (context, item, _) => AppointmentCard(item: item, money: money),
                  ),
                  PagedList<Payment>(
                    reloadKey: version,
                    padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
                    fetch: (page) => payments.mine(vehicleId: vehicleId, page: page),
                    empty: const EmptyView(
                      icon: Icons.receipt_long_outlined,
                      message: 'Za ovo vozilo još nema uplata.',
                    ),
                    itemBuilder: (context, payment, _) => PaymentCard(payment: payment, money: money),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _Summary extends StatelessWidget {
  const _Summary({required this.vehicle});

  final Vehicle vehicle;

  @override
  Widget build(BuildContext context) {
    final last = vehicle.lastServiceAtUtc;
    final next = vehicle.nextServiceDueAtUtc;

    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
      child: Text(
        [
          vehicle.registrationPlate,
          Fmt.km(vehicle.currentMileageKm),
          'rezervacija: ${vehicle.appointmentCount}',
          if (last != null) 'zadnji servis ${Fmt.date(last)}',
          if (next != null) 'sljedeći ${Fmt.date(next)}',
        ].join(' • '),
        style: const TextStyle(color: AppColors.textSecondary),
      ),
    );
  }
}
