import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../data/models/activity.dart';
import '../formatting.dart';
import '../theme.dart';

/// A feed of user activity, newest first. An entry about an appointment opens it.
class ActivityList extends StatelessWidget {
  const ActivityList({required this.items, this.showActor = true, this.onOpen, super.key});

  final List<ActivityItem> items;

  /// Off where every entry is the same person's, as in one user's overview.
  final bool showActor;

  /// Called before an appointment is opened, e.g. to close the dialog the list is in.
  final VoidCallback? onOpen;

  static (IconData, Color) _style(String kind) => switch (kind) {
    'Registration' => (Icons.person_add_alt, AppColors.accent),
    'Booking' => (Icons.event_available_outlined, AppColors.success),
    'StatusChange' => (Icons.swap_horiz, AppColors.warning),
    'Payment' => (Icons.credit_card, AppColors.success),
    'Review' => (Icons.star_outline, AppColors.warning),
    _ => (Icons.directions_car_outlined, AppColors.textSecondary),
  };

  @override
  Widget build(BuildContext context) {
    if (items.isEmpty) {
      return const Text('Još nema zabilježene aktivnosti.', style: TextStyle(color: AppColors.textSecondary));
    }

    return Column(
      children: [
        for (final item in items)
          Builder(
            builder: (context) {
              final (icon, color) = _style(item.kind);
              final appointmentId = item.appointmentId;
              return ListTile(
                dense: true,
                contentPadding: EdgeInsets.zero,
                leading: Icon(icon, color: color),
                title: Text(showActor ? '${item.actorName} — ${item.text}' : item.text),
                subtitle: Text(Fmt.dateTime(item.atUtc), style: const TextStyle(color: AppColors.textSecondary)),
                trailing: appointmentId == null ? null : const Icon(Icons.chevron_right),
                onTap: appointmentId == null
                    ? null
                    : () {
                        onOpen?.call();
                        context.push('/appointments/$appointmentId');
                      },
              );
            },
          ),
      ],
    );
  }
}
