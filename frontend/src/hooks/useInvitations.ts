import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { invitationService } from '../api/invitationService';

const QUERY_KEY = ['invitations'] as const;

export function useInvitations() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: QUERY_KEY });

  const pending = useQuery({ queryKey: QUERY_KEY, queryFn: invitationService.getPending });
  const invite = useMutation({ mutationFn: invitationService.invite, onSuccess: refresh });
  const cancel = useMutation({ mutationFn: invitationService.cancel, onSuccess: refresh });

  return { pending, invite, cancel };
}
